using System.Net;
using System.Net.Http.Json;
using CourtHub.Api.Auth;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CourtHub.Api.Tests;

public sealed class WebAuthTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    // Cookies are passed by hand so that a test can replay an old one.
    private readonly HttpClient _client = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private Task<HttpResponseMessage> PostAsync(string action, string? cookie, object? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/auth/web/{action}") { Content = JsonContent.Create(body) };
        if (cookie is not null) request.Headers.Add("Cookie", $"{WebAuthEndpoints.CookieName}={cookie}");
        return _client.SendAsync(request);
    }

    private static string SetCookie(HttpResponseMessage response) => Assert.Single(response.Headers.GetValues("Set-Cookie"));
    private static string CookieValue(HttpResponseMessage response) => SetCookie(response).Split(';')[0].Split('=', 2)[1];

    private async Task<HttpResponseMessage> LoginAsync()
    {
        var credentials = new Credentials(ApiFixture.NewEmail(), ApiFixture.Password);
        (await _client.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
        var response = await PostAsync("login", null, credentials);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response;
    }

    [Fact]
    public async Task Refresh_token_is_only_in_a_protected_cookie()
    {
        var response = await LoginAsync();

        var attributes = SetCookie(response).ToLowerInvariant().Split("; ").Skip(1);
        Assert.Superset(new HashSet<string> { "httponly", "secure", "samesite=strict", "path=/api/auth/web" }, attributes.ToHashSet());
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("refresh", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(CookieValue(response), body);

        var tokens = await response.Content.ReadFromJsonAsync<WebTokenResponse>();
        Assert.Equal(HttpStatusCode.OK, (await api.CreateClient(tokens!.AccessToken).GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_the_cookie_and_replaying_the_old_one_ends_the_session()
    {
        var first = CookieValue(await LoginAsync());
        var refreshed = await PostAsync("refresh", first);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var second = CookieValue(refreshed);
        Assert.NotEqual(first, second);

        var replay = await PostAsync("refresh", first);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal("", CookieValue(replay));
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync("refresh", second)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_session_and_clears_the_cookie()
    {
        var cookie = CookieValue(await LoginAsync());
        var logout = await PostAsync("logout", cookie);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal("", CookieValue(logout));
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync("refresh", cookie)).StatusCode);
    }

    [Fact]
    public async Task Missing_cookie_and_wrong_password_are_rejected()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync("refresh", null)).StatusCode);
        var login = await PostAsync("login", null, new Credentials(ApiFixture.NewEmail(), "wrong password!"));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.False(login.Headers.Contains("Set-Cookie"));
    }
}
