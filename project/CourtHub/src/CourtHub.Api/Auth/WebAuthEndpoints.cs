namespace CourtHub.Api.Auth;

public sealed record WebTokenResponse(string AccessToken, int ExpiresIn);

/// <summary>
/// Browser variant of login, refresh and logout. The refresh token travels only in an HttpOnly cookie, so page
/// scripts cannot read it. SameSite=Strict keeps other sites from using it, which requires the web app and the
/// API to be served from the same site.
/// </summary>
public static class WebAuthEndpoints
{
    public const string CookieName = "courthub_refresh";
    private const string BasePath = "/api/auth/web";

    public static void MapWebAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var web = app.MapGroup(BasePath);
        web.MapPost("/login", LoginAsync);
        web.MapPost("/refresh", RefreshAsync);
        web.MapPost("/logout", LogoutAsync);
    }

    private static async Task<IResult> LoginAsync(
        Credentials request, HttpContext http, PasswordLogin login, TokenService tokens, CancellationToken ct)
    {
        var user = await login.VerifyAsync(request);
        return user is null
            ? AuthEndpoints.InvalidCredentials()
            : WithCookie(http, await tokens.StartSessionAsync(user.Id, ct));
    }

    private static async Task<IResult> RefreshAsync(HttpContext http, TokenService tokens, CancellationToken ct)
    {
        var current = http.Request.Cookies[CookieName];
        var response = string.IsNullOrEmpty(current) ? null : await tokens.RefreshAsync(current, ct);
        if (response is not null) return WithCookie(http, response);

        DeleteCookie(http);
        return AuthEndpoints.InvalidRefreshToken();
    }

    private static async Task<IResult> LogoutAsync(HttpContext http, TokenService tokens, CancellationToken ct)
    {
        if (http.Request.Cookies[CookieName] is { Length: > 0 } current) await tokens.EndSessionAsync(current, ct);
        DeleteCookie(http);
        return Results.NoContent();
    }

    private static IResult WithCookie(HttpContext http, TokenResponse tokens)
    {
        http.Response.Cookies.Append(CookieName, tokens.RefreshToken, Options(JwtSettings.RefreshTokenLifetime));
        return Results.Ok(new WebTokenResponse(tokens.AccessToken, tokens.ExpiresIn));
    }

    private static void DeleteCookie(HttpContext http) => http.Response.Cookies.Delete(CookieName, Options(null));

    // Browsers accept Secure cookies on http://localhost, so development needs no exception.
    private static CookieOptions Options(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = BasePath,
        MaxAge = maxAge
    };
}
