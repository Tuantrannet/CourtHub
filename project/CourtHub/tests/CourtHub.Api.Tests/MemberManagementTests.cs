using System.Net;
using System.Net.Http.Json;
using CourtHub.Api.Clubs;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Tests;

public sealed class MemberManagementTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static string Members(Guid clubId) => $"/api/clubs/{clubId}/manage/members";

    private static Task<HttpResponseMessage> AddAsync(Person caller, Guid clubId, string? email) =>
        caller.Client.PostAsJsonAsync(Members(clubId), new AddStaffRequest(email));

    private static Task<HttpResponseMessage> RemoveAsync(Person caller, Guid clubId, Guid userId) =>
        caller.Client.DeleteAsync($"{Members(clubId)}/{userId}");

    private async Task<(Person Owner, Guid ClubId)> NewClubAsync()
    {
        var owner = await api.SignInAsync();
        return (owner, await ApiFixture.CreateClubAsync(owner));
    }

    private Task<Dictionary<Guid, ClubRole>> StoredAsync(Guid clubId) => api.WithDbAsync(db =>
        db.ClubMemberships.Where(m => m.ClubId == clubId).ToDictionaryAsync(m => m.UserId, m => m.Role));

    [Fact]
    public async Task Staff_gain_and_lose_access_as_soon_as_the_owner_decides()
    {
        var (owner, clubId) = await NewClubAsync();
        var staff = await api.SignInAsync();
        var courts = $"/api/clubs/{clubId}/manage/courts";
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.Client.GetAsync(courts)).StatusCode);

        var added = await AddAsync(owner, clubId, $" {staff.Email.ToUpperInvariant()} ");
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Equal(new MemberResponse(staff.UserId, staff.Email, "Staff"),
            await added.Content.ReadFromJsonAsync<MemberResponse>());
        Assert.Equal(HttpStatusCode.OK, (await staff.Client.GetAsync(courts)).StatusCode);

        var members = await owner.Client.GetFromJsonAsync<List<MemberResponse>>(Members(clubId));
        Assert.Equal([(owner.UserId, "Owner"), (staff.UserId, "Staff")],
            members!.OrderBy(m => m.Role).Select(m => (m.UserId, m.Role)));

        Assert.Equal(HttpStatusCode.NoContent, (await RemoveAsync(owner, clubId, staff.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.Client.GetAsync(courts)).StatusCode);
    }

    [Fact]
    public async Task Owner_cannot_touch_the_members_of_another_club()
    {
        var a = await NewClubAsync();
        var b = await NewClubAsync();
        var staffOfB = await api.SignInAsync();
        await AddAsync(b.Owner, b.ClubId, staffOfB.Email);
        var before = await StoredAsync(b.ClubId);

        Assert.Equal(HttpStatusCode.Forbidden, (await a.Owner.Client.GetAsync(Members(b.ClubId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AddAsync(a.Owner, b.ClubId, a.Owner.Email)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await RemoveAsync(a.Owner, b.ClubId, staffOfB.UserId)).StatusCode);
        // Through the caller's own club, someone who only belongs to B is not a member.
        Assert.Equal(HttpStatusCode.NotFound, (await RemoveAsync(a.Owner, a.ClubId, staffOfB.UserId)).StatusCode);

        Assert.Equal(before, await StoredAsync(b.ClubId));
    }

    [Fact]
    public async Task Role_and_club_in_the_body_are_ignored()
    {
        var a = await NewClubAsync();
        var b = await NewClubAsync();
        var person = await api.SignInAsync();

        var response = await a.Owner.Client.PostAsJsonAsync(Members(a.ClubId),
            new { email = person.Email, role = "Owner", clubId = b.ClubId, userId = b.Owner.UserId });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(ClubRole.Staff, (await StoredAsync(a.ClubId))[person.UserId]);
        Assert.Equal([b.Owner.UserId], (await StoredAsync(b.ClubId)).Keys);
    }

    [Fact]
    public async Task Staff_and_anonymous_callers_cannot_manage_members()
    {
        var (owner, clubId) = await NewClubAsync();
        var staff = await api.SignInAsync();
        var friend = await api.SignInAsync();
        await AddAsync(owner, clubId, staff.Email);
        var before = await StoredAsync(clubId);
        var anonymous = new Person(api.CreateClient(), Guid.Empty, "");

        foreach (var (caller, expected) in new[] { (staff, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        {
            Assert.Equal(expected, (await caller.Client.GetAsync(Members(clubId))).StatusCode);
            Assert.Equal(expected, (await AddAsync(caller, clubId, friend.Email)).StatusCode);
            Assert.Equal(expected, (await RemoveAsync(caller, clubId, staff.UserId)).StatusCode);
        }
        Assert.Equal(before, await StoredAsync(clubId));
    }

    [Fact]
    public async Task Owner_is_neither_removed_nor_demoted()
    {
        var (owner, clubId) = await NewClubAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await RemoveAsync(owner, clubId, owner.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AddAsync(owner, clubId, owner.Email)).StatusCode);

        Assert.Equal(ClubRole.Owner, Assert.Single(await StoredAsync(clubId)).Value);
    }

    [Fact]
    public async Task Concurrent_additions_of_one_person_create_one_membership()
    {
        var (owner, clubId) = await NewClubAsync();
        var staff = await api.SignInAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => AddAsync(owner, clubId, staff.Email)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(2, (await StoredAsync(clubId)).Count);
    }

    [Fact]
    public async Task Unknown_people_and_missing_email_are_reported()
    {
        var (owner, clubId) = await NewClubAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await AddAsync(owner, clubId, ApiFixture.NewEmail())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(owner, clubId, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await RemoveAsync(owner, clubId, Guid.NewGuid())).StatusCode);
    }
}
