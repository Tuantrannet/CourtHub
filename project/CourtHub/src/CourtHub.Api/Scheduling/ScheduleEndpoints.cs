using System.Data;
using System.Text.Json.Serialization;
using CourtHub.Api.Auth;
using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Scheduling;

public sealed record PriceBandDto(string? From, string? To, decimal? PricePerHour);
public sealed record DayScheduleDto(
    [property: JsonConverter(typeof(JsonStringEnumConverter<DayOfWeek>))] DayOfWeek? Day,
    string? OpensAt, string? ClosesAt, List<PriceBandDto?>? Prices);
public sealed record ScheduleDto(List<DayScheduleDto?>? Days);

public static class ScheduleEndpoints
{
    private const int StepMinutes = 30;
    private const decimal MaxPricePerHour = 100_000_000m;

    public static void MapScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        var schedule = app.MapGroup("/api/clubs/{clubId:guid}/manage/schedule").RequireAuthorization(ClubPolicies.Member);
        schedule.MapGet("", GetAsync);
        schedule.MapPut("", ReplaceAsync).RequireAuthorization(ClubPolicies.Owner);
    }

    private static async Task<IResult> GetAsync(Guid clubId, CourtHubDbContext db, CancellationToken ct)
    {
        var days = await db.OpeningHours.AsNoTracking()
            .Where(o => o.ClubId == clubId)
            .Include(o => o.Prices)
            .ToListAsync(ct);
        return Results.Ok(ToDto(days));
    }

    /// <summary>Replaces the whole week at once, so opening hours and prices can never disagree.</summary>
    private static async Task<IResult> ReplaceAsync(
        Guid clubId, ScheduleDto request, CourtHubDbContext db, CancellationToken ct)
    {
        if (!TryRead(clubId, request, out var days, out var error))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["days"] = [error] });

        try
        {
            // Serializable: two owners saving at once must not end up with a mix of both schedules.
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await db.OpeningHours.Where(o => o.ClubId == clubId).ExecuteDeleteAsync(ct);
            db.OpeningHours.AddRange(days);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex.IsSerializationConflict())
        {
            return Results.Problem("Someone else changed the schedule at the same time. Reload and try again.",
                statusCode: StatusCodes.Status409Conflict);
        }
        return Results.Ok(ToDto(days));
    }

    private static ScheduleDto ToDto(IEnumerable<OpeningHours> days) => new(days
        .OrderBy(d => ((int)d.Day + 6) % 7) // Monday first
        .Select(DayScheduleDto? (d) => new DayScheduleDto(d.Day, ClockTime.Format(d.OpensAt), ClockTime.Format(d.ClosesAt),
            d.Prices.OrderBy(p => p.From)
                .Select(PriceBandDto? (p) => new PriceBandDto(ClockTime.Format(p.From), ClockTime.Format(p.To), p.PricePerHour))
                .ToList()))
        .ToList());

    private static bool TryRead(Guid clubId, ScheduleDto request, out List<OpeningHours> days, out string error)
    {
        days = [];
        error = "";
        if (request.Days is null) return Fail("days is required.", out error);

        foreach (var dto in request.Days)
        {
            if (dto?.Day is not { } day || !Enum.IsDefined(day)) return Fail("Every day needs a valid weekday.", out error);
            if (days.Any(d => d.Day == day)) return Fail($"{day} appears more than once.", out error);
            if (!TryReadRange(dto.OpensAt, dto.ClosesAt, out var opens, out var closes))
                return Fail($"{day}: opening hours must be HH:mm in steps of {StepMinutes} minutes, opening before closing.", out error);

            var hours = new OpeningHours { ClubId = clubId, Day = day, OpensAt = opens, ClosesAt = closes };
            foreach (var band in dto.Prices ?? [])
            {
                if (band is null || !TryReadRange(band.From, band.To, out var from, out var to))
                    return Fail($"{day}: price times must be HH:mm in steps of {StepMinutes} minutes.", out error);
                if (band.PricePerHour is not { } price || price is < 0 or > MaxPricePerHour || decimal.Round(price, 2) != price)
                    return Fail($"{day}: price must be between 0 and {MaxPricePerHour:0} with at most 2 decimals.", out error);
                hours.Prices.Add(new PricingRule { ClubId = clubId, Day = day, From = from, To = to, PricePerHour = price });
            }

            var next = opens;
            foreach (var price in hours.Prices.OrderBy(p => p.From))
            {
                if (price.From != next) break;
                next = price.To;
            }
            if (next != closes || hours.Prices.Sum(p => p.To - p.From) != closes - opens)
                return Fail($"{day}: prices must cover the opening hours exactly, without gaps or overlaps.", out error);
            days.Add(hours);
        }
        return true;

        static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }
    }

    private static bool TryReadRange(string? fromText, string? toText, out int from, out int to)
    {
        to = 0;
        return ClockTime.TryParse(fromText, out from) && ClockTime.TryParse(toText, out to)
            && from < to && from % StepMinutes == 0 && to % StepMinutes == 0;
    }
}
