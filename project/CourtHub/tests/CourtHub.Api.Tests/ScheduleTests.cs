using System.Net;
using System.Net.Http.Json;
using CourtHub.Api.Domain;
using CourtHub.Api.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Tests;

public sealed class ScheduleTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static string Url(Guid clubId) => $"/api/clubs/{clubId}/manage/schedule";

    private static DayScheduleDto Day(DayOfWeek day, string opens, string closes, params (string From, string To, decimal Price)[] prices) =>
        new(day, opens, closes, prices.Select(PriceBandDto? (p) => new PriceBandDto(p.From, p.To, p.Price)).ToList());

    private static ScheduleDto Week(params DayScheduleDto[] days) => new([.. days]);

    private async Task<(Person Owner, Guid ClubId)> NewClubAsync()
    {
        var owner = await api.SignInAsync();
        return (owner, await ApiFixture.CreateClubAsync(owner));
    }

    [Fact]
    public async Task Owner_replaces_the_whole_week_and_staff_can_read_it()
    {
        var (owner, clubId) = await NewClubAsync();
        var staff = await api.SignInAsync();
        await owner.Client.PostAsJsonAsync($"/api/clubs/{clubId}/manage/members", new { email = staff.Email });

        var first = Week(Day(DayOfWeek.Sunday, "06:00", "24:00", ("06:00", "24:00", 150_000)),
            Day(DayOfWeek.Monday, "06:00", "22:00", ("17:00", "22:00", 120_000), ("06:00", "17:00", 80_000)));
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.PutAsJsonAsync(Url(clubId), first)).StatusCode);

        var read = (await staff.Client.GetFromJsonAsync<ScheduleDto>(Url(clubId)))!;
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Sunday], read.Days!.Select(d => d!.Day!.Value));
        Assert.Equal([new PriceBandDto("06:00", "17:00", 80_000), new PriceBandDto("17:00", "22:00", 120_000)], read.Days![0]!.Prices!);
        Assert.Equal("24:00", read.Days![1]!.ClosesAt);

        var second = Week(Day(DayOfWeek.Tuesday, "08:00", "10:00", ("08:00", "10:00", 0)));
        await owner.Client.PutAsJsonAsync(Url(clubId), second);
        Assert.Equal(DayOfWeek.Tuesday, Assert.Single((await owner.Client.GetFromJsonAsync<ScheduleDto>(Url(clubId)))!.Days!)!.Day);
        Assert.Equal(1, await api.WithDbAsync(db => db.PricingRules.CountAsync(p => p.ClubId == clubId)));
    }

    [Fact]
    public async Task Only_the_owner_of_the_club_can_change_it()
    {
        var a = await NewClubAsync();
        var b = await NewClubAsync();
        var staffOfB = await api.SignInAsync();
        await b.Owner.Client.PostAsJsonAsync($"/api/clubs/{b.ClubId}/manage/members", new { email = staffOfB.Email });
        var week = Week(Day(DayOfWeek.Monday, "06:00", "07:00", ("06:00", "07:00", 1)));

        Assert.Equal(HttpStatusCode.Forbidden, (await a.Owner.Client.GetAsync(Url(b.ClubId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.Owner.Client.PutAsJsonAsync(Url(b.ClubId), week)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffOfB.Client.PutAsJsonAsync(Url(b.ClubId), week)).StatusCode);
        Assert.False(await api.WithDbAsync(db => db.OpeningHours.AnyAsync(o => o.ClubId == b.ClubId)));
    }

    public static TheoryData<string, ScheduleDto> Invalid() => new()
    {
        { "no days", new ScheduleDto(null) },
        { "duplicate day", Week(Day(DayOfWeek.Monday, "06:00", "07:00", ("06:00", "07:00", 1)), Day(DayOfWeek.Monday, "08:00", "09:00", ("08:00", "09:00", 1))) },
        { "closes before opening", Week(Day(DayOfWeek.Monday, "22:00", "06:00", ("22:00", "06:00", 1))) },
        { "not on the half hour", Week(Day(DayOfWeek.Monday, "06:15", "07:00", ("06:15", "07:00", 1))) },
        { "bad time", Week(Day(DayOfWeek.Monday, "6h", "25:00", ("06:00", "07:00", 1))) },
        { "no price", Week(Day(DayOfWeek.Monday, "06:00", "07:00")) },
        { "gap", Week(Day(DayOfWeek.Monday, "06:00", "10:00", ("06:00", "07:00", 1), ("08:00", "10:00", 1))) },
        { "overlap", Week(Day(DayOfWeek.Monday, "06:00", "10:00", ("06:00", "09:00", 1), ("08:00", "10:00", 1))) },
        { "price outside opening hours", Week(Day(DayOfWeek.Monday, "06:00", "10:00", ("06:00", "11:00", 1))) },
        { "negative price", Week(Day(DayOfWeek.Monday, "06:00", "07:00", ("06:00", "07:00", -1))) },
        { "too many decimals", Week(Day(DayOfWeek.Monday, "06:00", "07:00", ("06:00", "07:00", 1.001m))) },
    };

    [Theory]
    [MemberData(nameof(Invalid), DisableDiscoveryEnumeration = true)]
    public async Task Invalid_schedule_is_rejected_and_the_old_one_stays(string reason, ScheduleDto week)
    {
        var (owner, clubId) = await NewClubAsync();
        await owner.Client.PutAsJsonAsync(Url(clubId), Week(Day(DayOfWeek.Friday, "06:00", "07:00", ("06:00", "07:00", 1))));

        var response = await owner.Client.PutAsJsonAsync(Url(clubId), week);

        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, reason);
        Assert.Equal([DayOfWeek.Friday], await api.WithDbAsync(db => db.OpeningHours.Where(o => o.ClubId == clubId).Select(o => o.Day).ToListAsync()));
    }

    [Fact]
    public async Task Concurrent_changes_never_mix()
    {
        var (owner, clubId) = await NewClubAsync();
        DayOfWeek[] days = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

        var responses = await Task.WhenAll(days.Select(d =>
            owner.Client.PutAsJsonAsync(Url(clubId), Week(Day(d, "06:00", "07:00", ("06:00", "07:00", 1))))));

        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(1, await api.WithDbAsync(db => db.OpeningHours.CountAsync(o => o.ClubId == clubId)));
    }
}
