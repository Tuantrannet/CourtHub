using System.Linq.Expressions;
using System.Security.Claims;
using CourtHub.Api.Auth;
using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using CourtHub.Api.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Bookings;

/// <param name="RequestId">Chosen by the client. Sending the same id again returns the first booking.</param>
public sealed record CreateBookingRequest(Guid? CourtId, DateTime? StartAt, DateTime? EndAt, Guid? RequestId);

public sealed record BookingDto(
    Guid Id, Guid ClubId, string ClubName, string TimeZoneId, Guid CourtId, string CourtName,
    DateTime StartAt, DateTime EndAt, string Status, DateTime? HoldExpiresAt, decimal Price);
public sealed record ClubBookingDto(BookingDto Booking, string PlayerEmail);
public sealed record BookingPageDto(List<BookingDto> Items, int Page, bool HasMore);

public static class BookingEndpoints
{
    public const string RequestIdIndex = "IX_Bookings_PlayerId_RequestId";
    private const int PageSize = 20;
    private const int MaxAttempts = 3;

    public static void MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/bookings", CreateAsync).RequireAuthorization();
        app.MapPost("/api/bookings/{bookingId:guid}/cancel", CancelOwnAsync).RequireAuthorization();
        app.MapGet("/api/me/bookings", ListOwnAsync).RequireAuthorization();

        var manage = app.MapGroup("/api/clubs/{clubId:guid}/manage/bookings").RequireAuthorization(ClubPolicies.Member);
        manage.MapGet("", ListForClubAsync);
        manage.MapPost("/{bookingId:guid}/confirm", ConfirmAsync);
        manage.MapPost("/{bookingId:guid}/cancel", CancelForClubAsync);
    }

    private static async Task<IResult> CreateAsync(
        CreateBookingRequest request, ClaimsPrincipal principal, CourtHubDbContext db, CancellationToken ct)
    {
        // Without an offset, the server would have to guess which time zone was meant.
        if (request.CourtId is not { } courtId
            || request.StartAt is not { Kind: not DateTimeKind.Unspecified } start
            || request.EndAt is not { Kind: not DateTimeKind.Unspecified } end)
            return Invalid("courtId, startAt and endAt are required; times need an offset such as Z or +07:00.");

        var startUtc = start.ToUniversalTime();
        var endUtc = end.ToUniversalTime();
        var playerId = principal.GetUserId();

        // Answer a repeated request first: its time may no longer pass the rules below.
        if (await FindRepeatAsync() is { } repeat) return repeat;

        var now = DateTime.UtcNow;
        if (BookingRules.FindProblem(startUtc, endUtc, now) is { } problem) return Invalid(problem);

        var court = await db.Courts.AsNoTracking()
            .Where(c => c.Id == courtId && c.IsActive && c.Club.IsActive)
            .Select(c => new { c.ClubId, c.Club.TimeZoneId })
            .SingleOrDefaultAsync(ct);
        if (court is null) return Results.Problem("Court not found.", statusCode: StatusCodes.Status404NotFound);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(court.TimeZoneId);
        if (BookingRules.ToLocalSlot(zone, startUtc, endUtc) is not { } slot)
            return Invalid("A booking must start on the hour or half hour and stay within one day of the club.");

        var weekday = slot.Date.DayOfWeek;
        var hours = await db.OpeningHours.AsNoTracking().Include(o => o.Prices)
            .SingleOrDefaultAsync(o => o.ClubId == court.ClubId && o.Day == weekday, ct);
        if (hours is null || slot.From < hours.OpensAt || slot.To > hours.ClosesAt)
            return Invalid("The club is closed for all or part of that time.");

        var booking = new Booking
        {
            Id = Guid.NewGuid(),
            ClubId = court.ClubId,
            CourtId = courtId,
            PlayerId = playerId,
            RequestId = request.RequestId,
            StartAt = startUtc,
            EndAt = endUtc,
            Status = BookingStatus.Held,
            HoldExpiresAt = now + BookingRules.HoldDuration,
            PriceSnapshot = PriceCalculator.Calculate(hours.Prices, slot.From, slot.To),
            CreatedAt = now
        };

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using (var transaction = await db.Database.BeginTransactionAsync(ct))
                {
                    await LockCourtAsync(db.Courts.Where(c => c.Id == courtId), ct);
                    // The constraint cannot know the time, so release overdue holds before relying on it.
                    await BookingLifecycle.ExpireHoldsAsync(db.Bookings.Where(b => b.CourtId == courtId), now, ct);
                    db.Bookings.Add(booking);
                    await db.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                }
                return Results.Created($"/api/bookings/{booking.Id}", await LoadAsync(db, b => b.Id == booking.Id, ct));
            }
            // No availability check comes before this on purpose: only the database can decide between
            // requests that arrive together.
            catch (Exception ex) when (ex.IsExclusionViolation(CourtHubDbContext.BookingOverlapConstraint)
                || ex.IsUniqueViolation(RequestIdIndex))
            {
                db.ChangeTracker.Clear();
                return await FindRepeatAsync() ?? Conflict("Someone has just booked this court for that time.");
            }
            // The background worker does not take the court lock, so a rare deadlock with it is still possible.
            catch (Exception ex) when (ex.IsSerializationConflict() && attempt < MaxAttempts)
            {
                db.ChangeTracker.Clear();
            }
        }

        async Task<IResult?> FindRepeatAsync()
        {
            if (request.RequestId is null) return null;
            var earlier = await LoadAsync(db, b => b.PlayerId == playerId && b.RequestId == request.RequestId, ct);
            if (earlier is null) return null;
            return earlier.CourtId == courtId && earlier.StartAt == startUtc && earlier.EndAt == endUtc
                ? Results.Ok(earlier)
                : Conflict("This requestId was already used for a different booking.");
        }
    }

    private static async Task<IResult> CancelOwnAsync(
        Guid bookingId, ClaimsPrincipal principal, CourtHubDbContext db, CancellationToken ct)
    {
        var playerId = principal.GetUserId();
        var now = DateTime.UtcNow;
        var latestStart = now + BookingRules.PlayerCancelNotice;
        return await ChangeStatusAsync(db, b => b.Id == bookingId && b.PlayerId == playerId,
            b => (b.Status == BookingStatus.Held && b.StartAt > now)
                || (b.Status == BookingStatus.Confirmed && b.StartAt >= latestStart),
            BookingStatus.Cancelled,
            $"A confirmed booking can be cancelled up to {BookingRules.PlayerCancelNotice.TotalHours} hours before it starts.", ct);
    }

    private static Task<IResult> CancelForClubAsync(Guid clubId, Guid bookingId, CourtHubDbContext db, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return ChangeStatusAsync(db, b => b.Id == bookingId && b.ClubId == clubId,
            b => (b.Status == BookingStatus.Held || b.Status == BookingStatus.Confirmed) && b.StartAt > now,
            BookingStatus.Cancelled, "Only an upcoming booking can be cancelled.", ct);
    }

    private static Task<IResult> ConfirmAsync(Guid clubId, Guid bookingId, CourtHubDbContext db, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return ChangeStatusAsync(db, b => b.Id == bookingId && b.ClubId == clubId,
            b => b.Status == BookingStatus.Held && b.HoldExpiresAt > now && b.StartAt > now,
            BookingStatus.Confirmed, "Only a booking whose hold has not expired can be confirmed.", ct);
    }

    /// <summary>
    /// Makes changes to one court's bookings wait for each other until the transaction ends. The constraint alone
    /// already keeps the data right, but overlapping inserts then wait for each other in a circle, and PostgreSQL
    /// needs a second to notice each such deadlock. Updating the row to itself is how LINQ can lock it.
    /// </summary>
    private static Task<int> LockCourtAsync(IQueryable<Court> court, CancellationToken ct) =>
        court.ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, c => c.IsActive), ct);

    /// <summary>
    /// Changes the status with one conditional UPDATE, so a booking that changes in the meantime is left alone.
    /// Repeating a request that already succeeded returns the booking again.
    /// </summary>
    private static async Task<IResult> ChangeStatusAsync(
        CourtHubDbContext db, Expression<Func<Booking, bool>> visible, Expression<Func<Booking, bool>> allowed,
        BookingStatus target, string refusal, CancellationToken ct)
    {
        int changed;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            // PostgreSQL checks the overlap constraint again when a booking is confirmed, so this needs the lock too.
            var courtIds = db.Bookings.Where(visible).Select(b => b.CourtId);
            await LockCourtAsync(db.Courts.Where(c => courtIds.Contains(c.Id)), ct);
            changed = await db.Bookings.Where(visible).Where(allowed)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, target), ct);
            await transaction.CommitAsync(ct);
        }
        var booking = await LoadAsync(db, visible, ct);
        if (booking is null) return Results.Problem("Booking not found.", statusCode: StatusCodes.Status404NotFound);
        return changed > 0 || booking.Status == target.ToString() ? Results.Ok(booking) : Conflict(refusal);
    }

    private static async Task<IResult> ListOwnAsync(
        ClaimsPrincipal principal, CourtHubDbContext db, CancellationToken ct, int page = 1)
    {
        if (page is < 1 or > 10_000) return Invalid("page must be between 1 and 10000.");
        var playerId = principal.GetUserId();
        var rows = await Project(db.Bookings.Where(b => b.PlayerId == playerId)
                .OrderByDescending(b => b.StartAt).ThenBy(b => b.Id)
                .Skip((page - 1) * PageSize).Take(PageSize + 1))
            .ToListAsync(ct);
        return Results.Ok(new BookingPageDto(rows.Take(PageSize).Select(r => r.ToDto()).ToList(), page, rows.Count > PageSize));
    }

    /// <summary>Bookings of one day in the club's own time zone.</summary>
    private static async Task<IResult> ListForClubAsync(Guid clubId, DateOnly date, CourtHubDbContext db, CancellationToken ct)
    {
        if (date.Year is < 2000 or > 2100) return Invalid("date is out of range.");
        var timeZoneId = await db.Clubs.Where(c => c.Id == clubId).Select(c => c.TimeZoneId).SingleAsync(ct);
        var (start, end) = BookingRules.DayRange(TimeZoneInfo.FindSystemTimeZoneById(timeZoneId), date);
        var rows = await Project(db.Bookings
                .Where(b => b.ClubId == clubId && b.StartAt >= start && b.StartAt < end)
                .OrderBy(b => b.StartAt).ThenBy(b => b.Court.Name).ThenBy(b => b.CreatedAt))
            .ToListAsync(ct);
        return Results.Ok(rows.Select(r => new ClubBookingDto(r.ToDto(), r.PlayerEmail)).ToList());
    }

    private static async Task<BookingDto?> LoadAsync(
        CourtHubDbContext db, Expression<Func<Booking, bool>> filter, CancellationToken ct) =>
        (await Project(db.Bookings.Where(filter)).SingleOrDefaultAsync(ct))?.ToDto();

    private static IQueryable<BookingRow> Project(IQueryable<Booking> bookings) => bookings.AsNoTracking()
        .Select(b => new BookingRow(b.Id, b.ClubId, b.Club.Name, b.Club.TimeZoneId, b.CourtId, b.Court.Name,
            b.StartAt, b.EndAt, b.Status, b.HoldExpiresAt, b.PriceSnapshot, b.Player.Email!));

    private sealed record BookingRow(
        Guid Id, Guid ClubId, string ClubName, string TimeZoneId, Guid CourtId, string CourtName,
        DateTime StartAt, DateTime EndAt, BookingStatus Status, DateTime? HoldExpiresAt, decimal Price, string PlayerEmail)
    {
        public BookingDto ToDto()
        {
            var status = BookingRules.EffectiveStatus(Status, HoldExpiresAt, DateTime.UtcNow);
            return new BookingDto(Id, ClubId, ClubName, TimeZoneId, CourtId, CourtName, StartAt, EndAt,
                status.ToString(), status == BookingStatus.Held ? HoldExpiresAt : null, Price);
        }
    }

    private static IResult Invalid(string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["booking"] = [message] });

    private static IResult Conflict(string message) =>
        Results.Problem(message, statusCode: StatusCodes.Status409Conflict);
}
