using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CourtHub.Api.Auth;
using CourtHub.Api.Clubs;
using CourtHub.Api.Courts;
using CourtHub.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CourtHub.Api.Tests;

public sealed class CourtManagementTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private sealed record Person(HttpClient Client, Guid UserId);
    private sealed record OwnedClub(Person Owner, Guid ClubId, CourtResponse Court);

    private static string Courts(Guid clubId) => $"/api/clubs/{clubId}/manage/courts";
    private static string Court(Guid clubId, Guid courtId) => $"{Courts(clubId)}/{courtId}";

    private async Task<Person> SignInAsync()
    {
        var client = api.CreateClient((await api.RegisterAndLoginAsync()).AccessToken);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        return new Person(client, me.GetProperty("id").GetGuid());
    }

    private static async Task<Guid> CreateClubAsync(Person owner)
    {
        var response = await owner.Client.PostAsJsonAsync("/api/clubs",
            new CreateClubRequest("CLB Thử", $"clb-{Guid.NewGuid():N}", "Asia/Ho_Chi_Minh"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<CourtResponse> CreateCourtAsync(Person owner, Guid clubId, string name)
    {
        var response = await owner.Client.PostAsJsonAsync(Courts(clubId), new CreateCourtRequest(name));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CourtResponse>())!;
    }

    private async Task<OwnedClub> NewClubAsync()
    {
        var owner = await SignInAsync();
        var clubId = await CreateClubAsync(owner);
        return new OwnedClub(owner, clubId, await CreateCourtAsync(owner, clubId, "Sân 1"));
    }

    private Task<int> AddStaffAsync(Guid clubId, Guid userId) => api.WithDbAsync(db =>
    {
        db.ClubMemberships.Add(new ClubMembership { ClubId = clubId, UserId = userId, Role = ClubRole.Staff });
        return db.SaveChangesAsync();
    });

    private Task<List<CourtResponse>> StoredCourtsAsync(Guid clubId) => api.WithDbAsync(db => db.Courts
        .Where(c => c.ClubId == clubId).OrderBy(c => c.Name)
        .Select(c => new CourtResponse(c.Id, c.ClubId, c.Name, c.IsActive)).ToListAsync());

    private static Task<HttpResponseMessage[]> TryWritesAsync(HttpClient client, Guid clubId, Guid courtId) => Task.WhenAll(
        client.PostAsJsonAsync(Courts(clubId), new CreateCourtRequest("Sân lạ")),
        client.PutAsJsonAsync(Court(clubId, courtId), new UpdateCourtRequest("Bị sửa", false)),
        client.DeleteAsync(Court(clubId, courtId)));

    private static Task<HttpResponseMessage[]> TryReadsAsync(HttpClient client, Guid clubId, Guid courtId) =>
        Task.WhenAll(client.GetAsync(Courts(clubId)), client.GetAsync(Court(clubId, courtId)));

    [Fact]
    public async Task Owner_can_manage_courts_and_inactive_ones_disappear_from_the_public_list()
    {
        var (owner, clubId, court) = await NewClubAsync();

        var updated = await owner.Client.PutAsJsonAsync(Court(clubId, court.Id), new UpdateCourtRequest(" Sân VIP ", false));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var managed = Assert.Single((await owner.Client.GetFromJsonAsync<List<CourtResponse>>(Courts(clubId)))!);
        Assert.Equal(new CourtResponse(court.Id, clubId, "Sân VIP", false), managed);
        Assert.Empty((await api.CreateClient().GetFromJsonAsync<JsonElement>($"/api/clubs/{clubId}/courts")).EnumerateArray());

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.DeleteAsync(Court(clubId, court.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync(Court(clubId, court.Id))).StatusCode);
    }

    [Fact]
    public async Task Owner_of_another_club_cannot_read_or_change_anything()
    {
        var a = await NewClubAsync();
        var b = await NewClubAsync();

        var responses = (await TryReadsAsync(a.Owner.Client, b.ClubId, b.Court.Id))
            .Concat(await TryWritesAsync(a.Owner.Client, b.ClubId, b.Court.Id));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal([b.Court], await StoredCourtsAsync(b.ClubId));
    }

    [Fact]
    public async Task Court_id_of_another_club_is_not_found_through_my_own_club()
    {
        var a = await NewClubAsync();
        var b = await NewClubAsync();
        var mixedUrl = Court(a.ClubId, b.Court.Id);

        var responses = new[]
        {
            await a.Owner.Client.GetAsync(mixedUrl),
            await a.Owner.Client.PutAsJsonAsync(mixedUrl, new UpdateCourtRequest("Bị sửa", false)),
            await a.Owner.Client.DeleteAsync(mixedUrl)
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Equal([b.Court], await StoredCourtsAsync(b.ClubId));
    }

    [Fact]
    public async Task Club_id_in_the_body_is_ignored()
    {
        var a = await NewClubAsync();
        var b = await NewClubAsync();

        var created = await a.Owner.Client.PostAsJsonAsync(Courts(a.ClubId), new { name = "Sân 2", clubId = b.ClubId });
        var moved = await a.Owner.Client.PutAsJsonAsync(Court(a.ClubId, a.Court.Id),
            new { name = "Sân 1", isActive = true, clubId = b.ClubId });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.Equal(["Sân 1", "Sân 2"], (await StoredCourtsAsync(a.ClubId)).Select(c => c.Name));
        Assert.Equal([b.Court], await StoredCourtsAsync(b.ClubId));
    }

    [Fact]
    public async Task Staff_can_read_but_not_change_courts()
    {
        var club = await NewClubAsync();
        var staff = await SignInAsync();
        await AddStaffAsync(club.ClubId, staff.UserId);

        Assert.All(await TryReadsAsync(staff.Client, club.ClubId, club.Court.Id),
            r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.All(await TryWritesAsync(staff.Client, club.ClubId, club.Court.Id),
            r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal([club.Court], await StoredCourtsAsync(club.ClubId));
    }

    [Fact]
    public async Task Owner_of_one_club_who_is_staff_in_another_keeps_the_roles_apart()
    {
        var mine = await NewClubAsync();
        var other = await NewClubAsync();
        await AddStaffAsync(other.ClubId, mine.Owner.UserId);

        await CreateCourtAsync(mine.Owner, mine.ClubId, "Sân 2");
        Assert.All(await TryWritesAsync(mine.Owner.Client, other.ClubId, other.Court.Id),
            r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal([other.Court], await StoredCourtsAsync(other.ClubId));
    }

    [Fact]
    public async Task Removing_a_membership_takes_effect_on_the_existing_token()
    {
        var club = await NewClubAsync();
        var staff = await SignInAsync();
        await AddStaffAsync(club.ClubId, staff.UserId);
        Assert.Equal(HttpStatusCode.OK, (await staff.Client.GetAsync(Courts(club.ClubId))).StatusCode);

        await api.WithDbAsync(db => db.ClubMemberships.Where(m => m.UserId == staff.UserId).ExecuteDeleteAsync());

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.Client.GetAsync(Courts(club.ClubId))).StatusCode);
    }

    [Fact]
    public async Task Anonymous_caller_is_rejected_everywhere()
    {
        var club = await NewClubAsync();
        var anonymous = api.CreateClient();
        var responses = (await TryReadsAsync(anonymous, club.ClubId, club.Court.Id))
            .Concat(await TryWritesAsync(anonymous, club.ClubId, club.Court.Id));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
        Assert.Equal([club.Court], await StoredCourtsAsync(club.ClubId));
    }

    [Fact]
    public async Task Court_name_is_unique_within_a_club_only()
    {
        var a = await NewClubAsync();
        var second = await CreateCourtAsync(a.Owner, a.ClubId, "Sân 2");

        // NewClubAsync always creates "Sân 1", so a second club proves the name can repeat across clubs.
        await NewClubAsync();
        var create = await a.Owner.Client.PostAsJsonAsync(Courts(a.ClubId), new CreateCourtRequest("Sân 1"));
        var rename = await a.Owner.Client.PutAsJsonAsync(Court(a.ClubId, second.Id), new UpdateCourtRequest("Sân 1", true));

        Assert.Equal(HttpStatusCode.Conflict, create.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, rename.StatusCode);
    }

    [Fact]
    public async Task Court_with_bookings_cannot_be_deleted()
    {
        var club = await NewClubAsync();
        var start = DateTime.UtcNow.AddDays(1);
        await api.WithDbAsync(db =>
        {
            db.Bookings.Add(new Booking
            {
                Id = Guid.NewGuid(), ClubId = club.ClubId, CourtId = club.Court.Id, PlayerId = club.Owner.UserId,
                StartAt = start, EndAt = start.AddHours(1), Status = BookingStatus.Confirmed, CreatedAt = DateTime.UtcNow
            });
            return db.SaveChangesAsync();
        });

        var response = await club.Owner.Client.DeleteAsync(Court(club.ClubId, club.Court.Id));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal([club.Court], await StoredCourtsAsync(club.ClubId));
    }

    [Fact]
    public async Task Invalid_input_is_rejected()
    {
        var club = await NewClubAsync();
        var responses = new[]
        {
            await club.Owner.Client.PostAsJsonAsync(Courts(club.ClubId), new CreateCourtRequest("   ")),
            await club.Owner.Client.PostAsJsonAsync(Courts(club.ClubId), new CreateCourtRequest(new string('x', 151))),
            await club.Owner.Client.PutAsJsonAsync(Court(club.ClubId, club.Court.Id), new UpdateCourtRequest("Sân 1", null))
        };
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
    }

    [Fact]
    public void Every_management_route_checks_the_club_role()
    {
        var routes = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.Contains("/manage")).ToList();

        Assert.NotEmpty(routes);
        Assert.All(routes, route =>
        {
            Assert.Contains("{clubId", route.RoutePattern.RawText);
            Assert.Contains(route.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                a => a.Policy is ClubPolicies.Member or ClubPolicies.Owner);
        });
    }
}
