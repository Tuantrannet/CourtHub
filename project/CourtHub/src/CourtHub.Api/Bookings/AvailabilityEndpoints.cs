using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using CourtHub.Api.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Bookings;

public sealed record SlotDto(string Time, DateTime StartAt, DateTime EndAt, decimal Price, bool IsFree);
public sealed record CourtSlotsDto(Guid Id, string Name, List<SlotDto> Slots);
public sealed record AvailabilityDto(DateOnly Date, string TimeZoneId, List<CourtSlotsDto> Courts);

public static class AvailabilityEndpoints
{
    public static void MapAvailabilityEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/clubs/{clubId:guid}/availability", GetAsync);

    /// <summary>
    /// A snapshot for choosing a time. It says nothing about who booked, and it is no guarantee: the overlap
    /// constraint decides when the booking is stored.
    /// </summary>
    private static async Task<IResult> GetAsync(Guid clubId, DateOnly date, CourtHubDbContext db, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var club = await db.Clubs.AsNoTracking().SingleOrDefaultAsync(c => c.Id == clubId && c.IsActive, ct);
        if (club is null) return Results.Problem("Club not found.", statusCode: StatusCodes.Status404NotFound);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(club.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
        if (date < today || date > today.AddDays(BookingRules.MaxDaysAhead))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["date"] = [$"Choose a date from today to {BookingRules.MaxDaysAhead} days ahead."]
            });

        var weekday = date.DayOfWeek;
        var hours = await db.OpeningHours.AsNoTracking().Include(o => o.Prices)
            .SingleOrDefaultAsync(o => o.ClubId == clubId && o.Day == weekday, ct);
        var courts = await db.Courts.AsNoTracking()
            .Where(c => c.ClubId == clubId && c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync(ct);

        var (dayStart, dayEnd) = BookingRules.DayRange(zone, date);
        // No booking is longer than MaxMinutes. Saying so lets the index skip the club's whole history.
        var earliestStart = dayStart.AddMinutes(-BookingRules.MaxMinutes);
        var taken = await db.Bookings.AsNoTracking()
            .Where(b => b.ClubId == clubId && b.StartAt > earliestStart && b.StartAt < dayEnd && b.EndAt > dayStart
                && (b.Status == BookingStatus.Confirmed || (b.Status == BookingStatus.Held && b.HoldExpiresAt > now)))
            .Select(b => new { b.CourtId, b.StartAt, b.EndAt })
            .ToListAsync(ct);

        var slots = SlotsOf(zone, date, hours);
        var latestStart = BookingRules.LatestStart(now); // falls in the middle of the last day
        return Results.Ok(new AvailabilityDto(date, club.TimeZoneId, courts.Select(court => new CourtSlotsDto(
            court.Id, court.Name,
            slots.Select(s => s with
            {
                IsFree = s.StartAt > now && s.StartAt <= latestStart
                    && !taken.Any(t => t.CourtId == court.Id && t.StartAt < s.EndAt && t.EndAt > s.StartAt)
            }).ToList())).ToList()));
    }

    private static List<SlotDto> SlotsOf(TimeZoneInfo zone, DateOnly date, OpeningHours? hours)
    {
        var slots = new List<SlotDto>();
        if (hours is null) return slots; // closed that day
        for (var from = hours.OpensAt; from < hours.ClosesAt; from += BookingRules.StepMinutes)
        {
            var to = from + BookingRules.StepMinutes;
            if (BookingRules.ToUtc(zone, date, from) is not { } start) continue; // skipped by a clock change
            slots.Add(new SlotDto(ClockTime.Format(from), start, start.AddMinutes(BookingRules.StepMinutes),
                PriceCalculator.Calculate(hours.Prices, from, to), IsFree: false));
        }
        return slots;
    }
}
