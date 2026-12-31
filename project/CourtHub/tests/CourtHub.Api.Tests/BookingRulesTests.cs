using CourtHub.Api.Bookings;
using CourtHub.Api.Domain;

namespace CourtHub.Api.Tests;

public sealed class BookingRulesTests
{
    private static readonly DateTime Now = new(2027, 1, 5, 3, 10, 0, DateTimeKind.Utc);
    private static readonly TimeZoneInfo Vietnam = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private static DateTime Utc(int month, int day, int hour, int minute = 0) => new(2027, month, day, hour, minute, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(1, 60, true)]
    [InlineData(1, 240, true)]
    [InlineData(1, 30, false)]
    [InlineData(1, 75, false)]
    [InlineData(1, 270, false)]
    [InlineData(1, -60, false)]
    [InlineData(0, 60, false)] // starts right now
    [InlineData(-1, 60, false)]
    [InlineData(30 * 24, 60, true)]
    [InlineData(30 * 24 + 1, 60, false)]
    public void Start_and_length_are_limited(int hoursAhead, int minutes, bool allowed)
    {
        var start = Now.AddHours(hoursAhead);
        Assert.Equal(allowed, BookingRules.FindProblem(start, start.AddMinutes(minutes), Now) is null);
    }

    [Fact]
    public void Club_day_differs_from_the_utc_day()
    {
        // 23:00 UTC on the 5th is 06:00 on the 6th in Vietnam.
        Assert.Equal(new LocalSlot(new DateOnly(2027, 1, 6), 360, 420), BookingRules.ToLocalSlot(Vietnam, Utc(1, 5, 23), Utc(1, 6, 0)));
        Assert.Equal((Utc(1, 5, 17), Utc(1, 6, 17)), BookingRules.DayRange(Vietnam, new DateOnly(2027, 1, 6)));
    }

    [Fact]
    public void A_booking_may_end_at_midnight_but_not_cross_it()
    {
        Assert.Equal(new LocalSlot(new DateOnly(2027, 1, 6), 1380, 1440), BookingRules.ToLocalSlot(Vietnam, Utc(1, 6, 16), Utc(1, 6, 17)));
        Assert.Null(BookingRules.ToLocalSlot(Vietnam, Utc(1, 6, 16), Utc(1, 6, 18)));
        Assert.Null(BookingRules.ToLocalSlot(Vietnam, Utc(1, 6, 10, 15), Utc(1, 6, 11, 15)));
    }

    [Fact]
    public void Clock_changes_are_handled()
    {
        // New York skips 02:00-03:00 on 14 March 2027.
        var day = new DateOnly(2027, 3, 14);
        Assert.Null(BookingRules.ToUtc(NewYork, day, 150));
        Assert.Null(BookingRules.ToLocalSlot(NewYork, Utc(3, 14, 6), Utc(3, 14, 8)));
        var (start, end) = BookingRules.DayRange(NewYork, day);
        Assert.Equal(23, (end - start).TotalHours);
    }

    [Fact]
    public void Overdue_hold_counts_as_expired()
    {
        Assert.Equal(BookingStatus.Expired, BookingRules.EffectiveStatus(BookingStatus.Held, Now, Now));
        Assert.Equal(BookingStatus.Held, BookingRules.EffectiveStatus(BookingStatus.Held, Now.AddSeconds(1), Now));
        Assert.Equal(BookingStatus.Confirmed, BookingRules.EffectiveStatus(BookingStatus.Confirmed, Now.AddDays(-1), Now));
    }
}
