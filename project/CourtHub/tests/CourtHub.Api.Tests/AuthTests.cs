using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CourtHub.Api.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CourtHub.Api.Tests;

public sealed class AuthTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private readonly HttpClient _client = api.CreateClient();

    private Task<HttpResponseMessage> Register(string? email, string? password) =>
        _client.PostAsJsonAsync("/api/auth/register", new Credentials(email, password));

    private Task<HttpResponseMessage> Login(string email, string password) =>
        _client.PostAsJsonAsync("/api/auth/login", new Credentials(email, password));

    private Task<HttpResponseMessage> Refresh(string token) =>
        _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(token));

    [Fact]
    public async Task Registered_user_can_log_in_and_read_own_profile()
    {
        var email = ApiFixture.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(email);

        var me = await api.CreateClient(tokens.AccessToken).GetFromJsonAsync<JsonElement>("/api/me");

        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.Empty(me.GetProperty("clubs").EnumerateArray());
    }

    [Theory]
    [InlineData("not-an-email", ApiFixture.Password)]
    [InlineData(null, ApiFixture.Password)]
    [InlineData("short@example.test", "too-short")]
    [InlineData("nopass@example.test", null)]
    public async Task Invalid_registration_is_rejected(string? email, string? password) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(email, password)).StatusCode);

    [Fact]
    public async Task Email_is_unique_regardless_of_case()
    {
        var email = ApiFixture.NewEmail();
        Assert.Equal(HttpStatusCode.Created, (await Register(email, ApiFixture.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Register(email.ToUpperInvariant(), ApiFixture.Password)).StatusCode);
    }

    [Fact]
    public async Task Concurrent_registrations_with_one_email_create_one_user()
    {
        var email = ApiFixture.NewEmail();
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Register(email, ApiFixture.Password)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await api.WithDbAsync(db => db.Users.CountAsync(u => u.Email == email)));
    }

    [Fact]
    public async Task Unknown_email_and_wrong_password_get_the_same_answer()
    {
        var email = ApiFixture.NewEmail();
        await Register(email, ApiFixture.Password);

        var wrongPassword = await Login(email, "wrong password!");
        var unknownEmail = await Login(ApiFixture.NewEmail(), ApiFixture.Password);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(await Detail(wrongPassword), await Detail(unknownEmail));

        static async Task<string?> Detail(HttpResponseMessage r) =>
            (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
    }

    [Fact]
    public async Task Account_is_locked_after_five_wrong_passwords()
    {
        var email = ApiFixture.NewEmail();
        await Register(email, ApiFixture.Password);
        for (var i = 0; i < 5; i++) await Login(email, "wrong password!");

        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(email, ApiFixture.Password)).StatusCode);
    }

    [Fact]
    public async Task Secrets_are_stored_only_as_hashes()
    {
        var email = ApiFixture.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(email);

        var user = await api.WithDbAsync(db => db.Users.AsNoTracking().SingleAsync(u => u.Email == email));
        var stored = await api.WithDbAsync(db => db.RefreshTokens.AsNoTracking().SingleAsync(t => t.UserId == user.Id));

        Assert.DoesNotContain(ApiFixture.Password, user.PasswordHash);
        Assert.NotEqual(tokens.RefreshToken, stored.TokenHash);
    }

    [Fact]
    public async Task Access_token_carries_no_role()
    {
        var tokens = await api.RegisterAndLoginAsync();
        var claims = new JsonWebToken(tokens.AccessToken).Claims.Select(c => c.Type);
        Assert.Equal(["aud", "exp", "iat", "iss", "jti", "nbf", "sub"], claims.Order());
    }

    [Fact]
    public async Task Profile_requires_a_valid_token()
    {
        var userId = Guid.NewGuid();
        string Token(string key, DateTime expires) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "courthub",
            Audience = "courthub-clients",
            NotBefore = expires.AddMinutes(-15),
            IssuedAt = expires.AddMinutes(-15),
            Expires = expires,
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString() },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256)
        });

        var forged = Token("another-signing-key-0123456789-abcdef", DateTime.UtcNow.AddMinutes(10));
        var expired = Token(ApiFixture.SigningKey, DateTime.UtcNow.AddMinutes(-5));
        // Correctly signed, but the user does not exist (any more).
        var orphan = Token(ApiFixture.SigningKey, DateTime.UtcNow.AddMinutes(10));

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/me")).StatusCode);
        foreach (var token in new[] { forged, expired, orphan })
            Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient(token).GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Reusing_a_refresh_token_ends_that_session_only()
    {
        var email = ApiFixture.NewEmail();
        var first = await api.RegisterAndLoginAsync(email);
        var otherDevice = await (await Login(email, ApiFixture.Password)).Content.ReadFromJsonAsync<TokenResponse>();

        var refreshed = await Refresh(first.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var second = await refreshed.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotEqual(first.RefreshToken, second!.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(first.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(second.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(otherDevice!.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Concurrent_refreshes_with_one_token_succeed_at_most_once()
    {
        var tokens = await api.RegisterAndLoginAsync();
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Refresh(tokens.RefreshToken)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task Expired_refresh_token_is_rejected()
    {
        var email = ApiFixture.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(email);
        await api.WithDbAsync(db => db.RefreshTokens.Where(t => t.User.Email == email)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTime.UtcNow.AddMinutes(-1))));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(tokens.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var tokens = await api.RegisterAndLoginAsync();
        var logout = await _client.PostAsJsonAsync("/api/auth/logout", new RefreshRequest(tokens.RefreshToken));

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(tokens.RefreshToken)).StatusCode);
    }

    [Fact]
    public void Api_refuses_to_start_without_a_signing_key_outside_development()
    {
        using var broken = api.WithWebHostBuilder(b => b.UseSetting("Jwt:SigningKey", ""));
        var error = Assert.Throws<InvalidOperationException>(() => broken.CreateClient());
        Assert.Contains("Jwt:SigningKey", error.Message);
    }
}
