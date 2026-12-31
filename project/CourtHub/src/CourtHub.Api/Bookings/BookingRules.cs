using CourtHub.Api.Domain;
using CourtHub.Api.Scheduling;

namespace CourtHub.Api.Bookings;

/// <summary>A time range on one local day of a club, in minutes after local midnight.</summary>
public readonly record struct LocalSlot(DateOnly Date, int From, int To);

/// <summary>Booking rules from ADR-002. Pure functions: the caller supplies the current time.</summary>
public static class BookingRules
{
    public const int StepMinutes = 30;
    public const int MinMinutes = 60;
    public const int MaxMinutes = 240;
    public const int MaxDaysAhead = 30;
    public static readonly TimeSpan HoldDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan PlayerCancelNotice = TimeSpan.FromHours(2);

    public static DateTime LatestStart(DateTime nowUtc) => nowUtc.AddDays(MaxDaysAhead);

    /// <summary>Returns the reason a request breaks the general rules, or null when it is fine.</summary>
    public static string? FindProblem(DateTime startUtc, DateTime endUtc, DateTime nowUtc)
    {
        if (startUtc <= nowUtc) return "The start time must be in the future.";
        if (startUtc > LatestStart(nowUtc)) return $"Bookings open {MaxDaysAhead} days ahead.";
        var minutes = (endUtc - startUtc).TotalMinutes;
        if (minutes is < MinMinutes or > MaxMinutes || minutes % StepMinutes != 0)
            return $"A booking lasts {MinMinutes} to {MaxMinutes} minutes in steps of {StepMinutes}.";
        return null;
    }

    /// <summary>
    /// Expresses the range in club time. Null when it crosses midnight, is off the half-hour grid, or the clocks
    /// change in between, because opening hours and prices are only defined for whole steps of one local day.
    /// </summary>
    public static LocalSlot? ToLocalSlot(TimeZoneInfo zone, DateTime startUtc, DateTime endUtc)
    {
        var start = TimeZoneInfo.ConvertTimeFromUtc(startUtc, zone);
        var midnight = start.Date;
        var from = (start - midnight).TotalMinutes;
        var to = (TimeZoneInfo.ConvertTimeFromUtc(endUtc, zone) - midnight).TotalMinutes;
        if (from % StepMinutes != 0 || to > ClockTime.EndOfDay || to - from != (endUtc - startUtc).TotalMinutes) return null;
        return new LocalSlot(DateOnly.FromDateTime(midnight), (int)from, (int)to);
    }

    /// <summary>UTC instant of a club-local time, or null when the clocks skip it.</summary>
    public static DateTime? ToUtc(TimeZoneInfo zone, DateOnly date, int minutes)
    {
        var local = date.ToDateTime(TimeOnly.MinValue).AddMinutes(minutes);
        return zone.IsInvalidTime(local) ? null : TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    /// <summary>UTC range of a local day. Midnight itself can be skipped by a clock change, hence the fallback.</summary>
    public static (DateTime Start, DateTime End) DayRange(TimeZoneInfo zone, DateOnly date)
    {
        return (StartOf(date), StartOf(date.AddDays(1)));

        DateTime StartOf(DateOnly day) => ToUtc(zone, day, 0) ?? ToUtc(zone, day, 60)!.Value;
    }

    /// <summary>A hold past its deadline no longer counts, even before the background worker has marked it.</summary>
    public static BookingStatus EffectiveStatus(BookingStatus stored, DateTime? holdExpiresAt, DateTime nowUtc) =>
        stored == BookingStatus.Held && holdExpiresAt <= nowUtc ? BookingStatus.Expired : stored;
}
