using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CourtHub.Api.Clubs;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Tests;

public sealed class ClubTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static string NewSlug() => $"clb-{Guid.NewGuid():N}";

    private static CreateClubRequest Valid(string slug) => new("CLB Thử Nghiệm", slug, "Asia/Ho_Chi_Minh");

    private async Task<HttpClient> SignedInClientAsync() =>
        api.CreateClient((await api.RegisterAndLoginAsync()).AccessToken);

    [Fact]
    public async Task Creator_becomes_the_only_owner()
    {
        var client = await SignedInClientAsync();
        var response = await client.PostAsJsonAsync("/api/clubs", Valid(NewSlug()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var clubId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        var club = Assert.Single(me.GetProperty("clubs").EnumerateArray());
        Assert.Equal(clubId, club.GetProperty("clubId").GetGuid());
        Assert.Equal("Owner", club.GetProperty("role").GetString());

        var membership = await api.WithDbAsync(db => db.ClubMemberships.AsNoTracking().SingleAsync(m => m.ClubId == clubId));
        Assert.Equal(me.GetProperty("id").GetGuid(), membership.UserId);
    }

    [Fact]
    public async Task Another_user_does_not_see_the_club_as_theirs()
    {
        await (await SignedInClientAsync()).PostAsJsonAsync("/api/clubs", Valid(NewSlug()));
        var me = await (await SignedInClientAsync()).GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Empty(me.GetProperty("clubs").EnumerateArray());
    }

    [Fact]
    public async Task Extra_body_fields_cannot_choose_the_owner_or_the_id()
    {
        var victim = await (await SignedInClientAsync()).GetFromJsonAsync<JsonElement>("/api/me");
        var victimId = victim.GetProperty("id").GetGuid();
        var attacker = await SignedInClientAsync();
        var chosenId = Guid.NewGuid();

        var response = await attacker.PostAsJsonAsync("/api/clubs", new
        {
            id = chosenId, name = "CLB Giả", slug = NewSlug(), timeZoneId = "Asia/Ho_Chi_Minh",
            userId = victimId, ownerId = victimId, role = "Staff"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False(await api.WithDbAsync(db => db.ClubMemberships.AnyAsync(m => m.UserId == victimId)));
        Assert.False(await api.WithDbAsync(db => db.Clubs.AnyAsync(c => c.Id == chosenId)));
    }

    [Fact]
    public async Task Anonymous_caller_cannot_create_a_club()
    {
        var slug = NewSlug();
        var response = await api.CreateClient().PostAsJsonAsync("/api/clubs", Valid(slug));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(await api.WithDbAsync(db => db.Clubs.AnyAsync(c => c.Slug == slug)));
    }

    [Fact]
    public async Task Concurrent_requests_for_one_slug_create_one_club_with_one_owner()
    {
        var slug = NewSlug();
        var clients = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SignedInClientAsync()));
        var responses = await Task.WhenAll(clients.Select(c => c.PostAsJsonAsync("/api/clubs", Valid(slug))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var owners = await api.WithDbAsync(db => db.ClubMemberships
            .Where(m => m.Club.Slug == slug).Select(m => m.Role).ToListAsync());
        Assert.Equal([ClubRole.Owner], owners);
    }

    [Fact]
    public async Task Club_is_not_saved_when_the_owner_membership_fails()
    {
        var slug = NewSlug();
        var unknownUser = ApiFixture.CreateAccessToken(Guid.NewGuid(), DateTime.UtcNow.AddMinutes(10));

        var response = await api.CreateClient(unknownUser).PostAsJsonAsync("/api/clubs", Valid(slug));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(await api.WithDbAsync(db => db.Clubs.AnyAsync(c => c.Slug == slug)));
    }

    [Theory]
    [InlineData("", "clb-hop-le", "Asia/Ho_Chi_Minh")]
    [InlineData("CLB", "Có Dấu", "Asia/Ho_Chi_Minh")]
    [InlineData("CLB", "-clb", "Asia/Ho_Chi_Minh")]
    [InlineData("CLB", null, "Asia/Ho_Chi_Minh")]
    [InlineData("CLB", "clb-hop-le", "SE Asia Standard Time")]
    [InlineData("CLB", "clb-hop-le", "Sao/Hoa")]
    [InlineData("CLB", "clb-hop-le", null)]
    public async Task Invalid_club_is_rejected(string? name, string? slug, string? timeZoneId)
    {
        var client = await SignedInClientAsync();
        var response = await client.PostAsJsonAsync("/api/clubs", new CreateClubRequest(name, slug, timeZoneId));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
