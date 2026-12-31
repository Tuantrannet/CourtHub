using System.Net;
using System.Net.Http.Json;
using CourtHub.Api.Bookings;
using CourtHub.Api.Courts;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Tests;

public sealed class BookingTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private static readonly DateOnly Date = DateOnly.FromDateTime(DateTime.UtcNow + VietnamOffset).AddDays(3);

    private sealed record Club(Person Owner, Guid Id, Guid CourtId, Guid OtherCourtId)
    {
        public string Manage => $"/api/clubs/{Id}/manage/bookings";
        public string Availability => $"/api/clubs/{Id}/availability?date={Date:yyyy-MM-dd}";
    }

    /// <summary>Club time on the test day, as UTC.</summary>
    private static DateTime At(double hour) =>
        DateTime.SpecifyKind(Date.ToDateTime(TimeOnly.MinValue).AddHours(hour) - VietnamOffset, DateTimeKind.Utc);

    /// <summary>Open 06:00-22:00 every day: 80,000 before 17:00 and 120,000 after.</summary>
    private async Task<Club> NewClubAsync()
    {
        var owner = await api.SignInAsync();
        var id = await ApiFixture.CreateClubAsync(owner);
        await SetPricesAsync(owner, id, 80_000, 120_000);
        var courts = new List<Guid>();
        foreach (var name in new[] { "Sân 1", "Sân 2" })
        {
            var response = await owner.Client.PostAsJsonAsync($"/api/clubs/{id}/manage/courts", new CreateCourtRequest(name));
            courts.Add((await response.Content.ReadFromJsonAsync<CourtResponse>())!.Id);
        }
        return new Club(owner, id, courts[0], courts[1]);
    }

    private static async Task SetPricesAsync(Person owner, Guid clubId, decimal day, decimal evening)
    {
        var days = Enum.GetNames<DayOfWeek>().Select(name => new
        {
            day = name, opensAt = "06:00", closesAt = "22:00",
            prices = new[] { new { from = "06:00", to = "17:00", pricePerHour = day }, new { from = "17:00", to = "22:00", pricePerHour = evening } }
        });
        (await owner.Client.PutAsJsonAsync($"/api/clubs/{clubId}/manage/schedule", new { days })).EnsureSuccessStatusCode();
    }

    private static Task<HttpResponseMessage> BookAsync(Person player, Guid courtId, double from, double to, Guid? requestId = null) =>
        player.Client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest(courtId, At(from), At(to), requestId));

    private static async Task<BookingDto> BookOkAsync(Person player, Guid courtId, double from, double to)
    {
        var response = await BookAsync(player, courtId, from, to);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BookingDto>())!;
    }

    private static Task<HttpResponseMessage> CancelAsync(Person player, Guid id) => player.Client.PostAsync($"/api/bookings/{id}/cancel", null);
    private static Task<HttpResponseMessage> StaffAsync(Person caller, Club club, Guid id, string action) =>
        caller.Client.PostAsync($"{club.Manage}/{id}/{action}", null);

    private Task<BookingStatus> StatusAsync(Guid id) =>
        api.WithDbAsync(db => db.Bookings.Where(b => b.Id == id).Select(b => b.Status).SingleAsync());

    private Task<int> ExpireHoldAsync(Guid id) => api.WithDbAsync(db => db.Bookings.Where(b => b.Id == id)
        .ExecuteUpdateAsync(s => s.SetProperty(b => b.HoldExpiresAt, DateTime.UtcNow.AddSeconds(-1))));

    private static async Task AssertStatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> call) =>
        Assert.Equal(expected, (await call).StatusCode);

    [Fact]
    public async Task New_booking_is_held_for_fifteen_minutes_at_the_current_price()
    {
        var club = await NewClubAsync();
        var player = await api.SignInAsync();

        var booking = await BookOkAsync(player, club.CourtId, 16, 18);

        Assert.Equal(("Held", 200_000m, club.Id), (booking.Status, booking.Price, booking.ClubId));
        Assert.Equal(At(16), booking.StartAt);
        Assert.InRange(booking.HoldExpiresAt!.Value - DateTime.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));

        await SetPricesAsync(club.Owner, club.Id, 1, 1);
        await StaffAsync(club.Owner, club, booking.Id, "confirm");
        var mine = await player.Client.GetFromJsonAsync<BookingPageDto>("/api/me/bookings");
        Assert.Equal(("Confirmed", 200_000m), (mine!.Items.Single().Status, mine.Items.Single().Price));
    }

    [Fact]
    public async Task Twenty_simultaneous_requests_give_one_booking_and_nineteen_conflicts()
    {
        var club = await NewClubAsync();
        var players = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => api.SignInAsync()));

        for (var hour = 7; hour < 10; hour++)
        {
            var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => BookAsync(players[i % 5], club.CourtId, hour, hour + 1)));
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
            Assert.Equal(19, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        }
        Assert.Equal(3, await api.WithDbAsync(db => db.Bookings.CountAsync(b => b.CourtId == club.CourtId)));
    }

    [Fact]
    public async Task Confirming_while_others_try_to_book_the_same_time_always_works()
    {
        var club = await NewClubAsync();
        var (holder, other) = (await api.SignInAsync(), await api.SignInAsync());

        for (var hour = 7; hour < 19; hour++)
        {
            var held = await BookOkAsync(holder, club.CourtId, hour, hour + 1);
            var rivals = Enumerable.Range(0, 6).Select(_ => BookAsync(other, club.CourtId, hour, hour + 1)).ToList();
            await AssertStatusAsync(HttpStatusCode.OK, StaffAsync(club.Owner, club, held.Id, "confirm"));
            Assert.All(await Task.WhenAll(rivals), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        }
    }

    [Fact]
    public async Task Neighbouring_times_and_other_courts_stay_bookable()
    {
        var club = await NewClubAsync();
        var player = await api.SignInAsync();
        await BookOkAsync(player, club.CourtId, 18, 20);

        await AssertStatusAsync(HttpStatusCode.Conflict, BookAsync(player, club.CourtId, 19, 21));
        await BookOkAsync(player, club.CourtId, 20, 21);
        await BookOkAsync(player, club.CourtId, 17, 18);
        await BookOkAsync(player, club.OtherCourtId, 18, 20);
    }

    [Theory]
    [InlineData(5, 7)] // before opening
    [InlineData(21, 23)] // past closing
    [InlineData(8.25, 9.25)] // off the grid
    [InlineData(8, 8.5)] // too short
    [InlineData(8, 13)] // too long
    [InlineData(9, 8)]
    [InlineData(-96, -95)] // in the past
    [InlineData(31 * 24, 31 * 24 + 1)] // too far ahead
    public async Task Times_outside_the_rules_are_rejected(double from, double to)
    {
        var club = await NewClubAsync();
        await AssertStatusAsync(HttpStatusCode.BadRequest, BookAsync(club.Owner, club.CourtId, from, to));
    }

    [Fact]
    public async Task Time_without_an_offset_is_rejected_and_any_offset_is_understood()
    {
        var club = await NewClubAsync();
        Task<HttpResponseMessage> Send(string suffix) => club.Owner.Client.PostAsJsonAsync("/api/bookings",
            new { courtId = club.CourtId, startAt = $"{Date:yyyy-MM-dd}T18:00:00{suffix}", endAt = $"{Date:yyyy-MM-dd}T19:00:00{suffix}" });

        await AssertStatusAsync(HttpStatusCode.BadRequest, Send(""));
        var response = await Send("+07:00");
        Assert.Equal(At(18), (await response.Content.ReadFromJsonAsync<BookingDto>())!.StartAt);
    }

    [Fact]
    public async Task Unknown_and_inactive_courts_cannot_be_booked()
    {
        var club = await NewClubAsync();
        await club.Owner.Client.PutAsJsonAsync($"/api/clubs/{club.Id}/manage/courts/{club.OtherCourtId}", new UpdateCourtRequest("Sân 2", false));

        await AssertStatusAsync(HttpStatusCode.NotFound, BookAsync(club.Owner, club.OtherCourtId, 8, 9));
        await AssertStatusAsync(HttpStatusCode.NotFound, BookAsync(club.Owner, Guid.NewGuid(), 8, 9));
        await AssertStatusAsync(HttpStatusCode.Unauthorized,
            BookAsync(new Person(api.CreateClient(), Guid.Empty, ""), club.CourtId, 8, 9));
    }

    [Fact]
    public async Task Repeating_a_request_id_never_books_twice()
    {
        var club = await NewClubAsync();
        var player = await api.SignInAsync();
        var requestId = Guid.NewGuid();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => BookAsync(player, club.CourtId, 8, 9, requestId)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var ids = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<BookingDto>())!.Id));
        Assert.Single(ids.Distinct());

        await AssertStatusAsync(HttpStatusCode.Conflict, BookAsync(player, club.CourtId, 10, 11, requestId));
        // The id belongs to one player; someone else using it does not see that booking.
        await AssertStatusAsync(HttpStatusCode.Conflict, BookAsync(await api.SignInAsync(), club.CourtId, 8, 9, requestId));
    }

    [Fact]
    public async Task Overdue_hold_frees_the_court_and_can_no_longer_be_confirmed()
    {
        var club = await NewClubAsync();
        var first = await BookOkAsync(await api.SignInAsync(), club.CourtId, 8, 9);
        await ExpireHoldAsync(first.Id);

        await AssertStatusAsync(HttpStatusCode.Conflict, StaffAsync(club.Owner, club, first.Id, "confirm"));
        await BookOkAsync(await api.SignInAsync(), club.CourtId, 8, 9);
        Assert.Equal(BookingStatus.Expired, await StatusAsync(first.Id));
    }

    [Fact]
    public async Task Cancelling_frees_the_court_and_repeating_it_is_harmless()
    {
        var club = await NewClubAsync();
        var player = await api.SignInAsync();
        var booking = await BookOkAsync(player, club.CourtId, 8, 9);

        await AssertStatusAsync(HttpStatusCode.OK, CancelAsync(player, booking.Id));
        await AssertStatusAsync(HttpStatusCode.OK, CancelAsync(player, booking.Id));
        await AssertStatusAsync(HttpStatusCode.Conflict, StaffAsync(club.Owner, club, booking.Id, "confirm"));
        await BookOkAsync(await api.SignInAsync(), club.CourtId, 8, 9);
    }

    [Fact]
    public async Task Player_needs_two_hours_notice_for_a_confirmed_booking_but_the_club_does_not()
    {
        var club = await NewClubAsync();
        var player = await api.SignInAsync();
        var booking = await BookOkAsync(player, club.CourtId, 8, 9);
        await AssertStatusAsync(HttpStatusCode.OK, StaffAsync(club.Owner, club, booking.Id, "confirm"));
        await AssertStatusAsync(HttpStatusCode.OK, StaffAsync(club.Owner, club, booking.Id, "confirm"));
        await api.WithDbAsync(db => db.Bookings.Where(b => b.Id == booking.Id).ExecuteUpdateAsync(s => s
            .SetProperty(b => b.StartAt, DateTime.UtcNow.AddMinutes(119)).SetProperty(b => b.EndAt, DateTime.UtcNow.AddMinutes(179))));

        await AssertStatusAsync(HttpStatusCode.Conflict, CancelAsync(player, booking.Id));
        Assert.Equal(BookingStatus.Confirmed, await StatusAsync(booking.Id));
        await AssertStatusAsync(HttpStatusCode.OK, StaffAsync(club.Owner, club, booking.Id, "cancel"));
        Assert.Equal(BookingStatus.Cancelled, await StatusAsync(booking.Id));
    }

    [Fact]
    public async Task Other_players_and_other_clubs_cannot_see_or_change_a_booking()
    {
        var club = await NewClubAsync();
        var rival = await NewClubAsync();
        var booking = await BookOkAsync(await api.SignInAsync(), club.CourtId, 8, 9);
        var stranger = await api.SignInAsync();

        await AssertStatusAsync(HttpStatusCode.NotFound, CancelAsync(stranger, booking.Id));
        Assert.Empty((await stranger.Client.GetFromJsonAsync<BookingPageDto>("/api/me/bookings"))!.Items);
        foreach (var action in new[] { "confirm", "cancel" })
        {
            await AssertStatusAsync(HttpStatusCode.Forbidden, StaffAsync(rival.Owner, club, booking.Id, action));
            await AssertStatusAsync(HttpStatusCode.NotFound, StaffAsync(rival.Owner, rival, booking.Id, action));
        }
        await AssertStatusAsync(HttpStatusCode.Forbidden, rival.Owner.Client.GetAsync($"{club.Manage}?date={Date:yyyy-MM-dd}"));
        Assert.Empty((await rival.Owner.Client.GetFromJsonAsync<List<ClubBookingDto>>($"{rival.Manage}?date={Date:yyyy-MM-dd}"))!);
        Assert.Equal(BookingStatus.Held, await StatusAsync(booking.Id));
    }

    [Fact]
    public async Task Staff_see_and_confirm_the_bookings_of_a_club_day()
    {
        var club = await NewClubAsync();
        var staff = await api.SignInAsync();
        await club.Owner.Client.PostAsJsonAsync($"/api/clubs/{club.Id}/manage/members", new { email = staff.Email });
        var player = await api.SignInAsync();
        var late = await BookOkAsync(player, club.CourtId, 21, 22);
        var early = await BookOkAsync(player, club.CourtId, 6, 7); // still the previous day in UTC
        await BookOkAsync(player, club.CourtId, 24 + 6, 24 + 7);

        var day = await staff.Client.GetFromJsonAsync<List<ClubBookingDto>>($"{club.Manage}?date={Date:yyyy-MM-dd}");

        Assert.Equal([early.Id, late.Id], day!.Select(b => b.Booking.Id));
        Assert.All(day!, b => Assert.Equal(player.Email, b.PlayerEmail));
        await AssertStatusAsync(HttpStatusCode.OK, StaffAsync(staff, club, early.Id, "confirm"));
    }

    [Fact]
    public async Task Availability_shows_free_time_and_price_to_anyone_but_not_who_booked()
    {
        var club = await NewClubAsync();
        var player = await api.SignInAsync();
        await BookOkAsync(player, club.CourtId, 16.5, 18);
        var overdue = await BookOkAsync(player, club.CourtId, 10, 11);
        await ExpireHoldAsync(overdue.Id);

        var response = await api.CreateClient().GetAsync(club.Availability);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(player.Email, text);
        Assert.DoesNotContain(player.UserId.ToString(), text);

        var courts = (await response.Content.ReadFromJsonAsync<AvailabilityDto>())!.Courts;
        Assert.Equal(["Sân 1", "Sân 2"], courts.Select(c => c.Name));
        Assert.Equal(["16:30", "17:00", "17:30"], courts[0].Slots.Where(s => !s.IsFree).Select(s => s.Time));
        Assert.All(courts[1].Slots, s => Assert.True(s.IsFree));
        Assert.Equal(32, courts[0].Slots.Count);
        Assert.Equal(("06:00", At(6), 40_000m), (courts[0].Slots[0].Time, courts[0].Slots[0].StartAt, courts[0].Slots[0].Price));
        Assert.Equal(60_000m, courts[0].Slots[^1].Price);
    }

    [Fact]
    public async Task Last_day_offers_only_times_that_can_be_booked()
    {
        var club = await NewClubAsync();
        var limit = DateTime.UtcNow.AddDays(BookingRules.MaxDaysAhead);
        var lastDay = DateOnly.FromDateTime(limit + VietnamOffset);
        var day = await api.CreateClient().GetFromJsonAsync<AvailabilityDto>($"/api/clubs/{club.Id}/availability?date={lastDay:yyyy-MM-dd}");

        // Ignore a slot that crosses the limit while the test runs.
        var slots = day!.Courts[0].Slots.Where(s => (s.StartAt - limit).Duration() > TimeSpan.FromMinutes(1)).ToList();
        Assert.NotEmpty(slots);
        Assert.All(slots, s => Assert.Equal(s.StartAt < limit, s.IsFree));
    }

    [Theory]
    [InlineData("2020-01-01", HttpStatusCode.BadRequest)]
    [InlineData("2099-01-01", HttpStatusCode.BadRequest)]
    [InlineData("hom-nay", HttpStatusCode.BadRequest)]
    public async Task Availability_needs_a_bookable_date(string date, HttpStatusCode expected)
    {
        var club = await NewClubAsync();
        await AssertStatusAsync(expected, api.CreateClient().GetAsync($"/api/clubs/{club.Id}/availability?date={date}"));
        await AssertStatusAsync(HttpStatusCode.NotFound, api.CreateClient().GetAsync($"/api/clubs/{Guid.NewGuid()}/availability?date={Date:yyyy-MM-dd}"));
    }

    [Fact]
    public async Task Lifecycle_expires_overdue_holds_and_completes_finished_bookings_only()
    {
        var club = await NewClubAsync();
        var player = await api.SignInAsync();
        var overdue = await BookOkAsync(player, club.CourtId, 6, 7);
        var held = await BookOkAsync(player, club.CourtId, 7, 8);
        var finished = await BookOkAsync(player, club.CourtId, 8, 9);
        var upcoming = await BookOkAsync(player, club.CourtId, 9, 10);
        await ExpireHoldAsync(overdue.Id);
        foreach (var b in new[] { finished, upcoming }) await StaffAsync(club.Owner, club, b.Id, "confirm");
        await api.WithDbAsync(db => db.Bookings.Where(b => b.Id == finished.Id).ExecuteUpdateAsync(s => s
            .SetProperty(b => b.StartAt, DateTime.UtcNow.AddHours(-2)).SetProperty(b => b.EndAt, DateTime.UtcNow.AddHours(-1))));

        await api.WithDbAsync(async db =>
            await BookingLifecycle.ExpireHoldsAsync(db.Bookings, DateTime.UtcNow, default)
            + await BookingLifecycle.CompleteFinishedAsync(db.Bookings, DateTime.UtcNow, default));

        Assert.Equal([BookingStatus.Expired, BookingStatus.Held, BookingStatus.Completed, BookingStatus.Confirmed],
            new[] { await StatusAsync(overdue.Id), await StatusAsync(held.Id), await StatusAsync(finished.Id), await StatusAsync(upcoming.Id) });
    }
}
