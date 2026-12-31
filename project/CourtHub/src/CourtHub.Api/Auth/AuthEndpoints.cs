using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Auth;

public sealed record Credentials(string? Email, string? Password);
public sealed record RefreshRequest(string? RefreshToken);

public static class AuthEndpoints
{
    private const int MaxEmailLength = 254;
    private const int MaxPasswordLength = 128;

    // Verified against when the email is unknown, so response time does not reveal which emails exist.
    private static readonly AppUser DummyUser = new();
    private static readonly string DummyHash =
        new PasswordHasher<AppUser>().HashPassword(DummyUser, Guid.NewGuid().ToString());

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/register", RegisterAsync);
        auth.MapPost("/login", LoginAsync);
        auth.MapPost("/refresh", RefreshAsync);
        auth.MapPost("/logout", LogoutAsync);
        app.MapGet("/api/me", MeAsync).RequireAuthorization();
    }

    private static async Task<IResult> RegisterAsync(Credentials request, UserManager<AppUser> users)
    {
        var email = request.Email?.Trim() ?? "";
        var password = request.Password ?? "";
        var errors = new Dictionary<string, string[]>();
        if (email.Length > MaxEmailLength || !new EmailAddressAttribute().IsValid(email))
            errors["email"] = ["Email is not valid."];
        if (password.Length > MaxPasswordLength)
            errors["password"] = [$"Password must be at most {MaxPasswordLength} characters."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var user = new AppUser { Id = Guid.NewGuid(), UserName = email, Email = email };
        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user, password);
        }
        catch (DbUpdateException ex) when (
            ex.IsUniqueViolation(CourtHubDbContext.UserEmailIndex) || ex.IsUniqueViolation(CourtHubDbContext.UserNameIndex))
        {
            // Two registrations passed Identity's check at the same time; the unique index stopped the second.
            return EmailTaken();
        }

        if (result.Succeeded) return Results.Created("/api/me", new { user.Id, user.Email });
        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail)
                or nameof(IdentityErrorDescriber.DuplicateUserName)))
            return EmailTaken();
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["password"] = result.Errors.Select(e => e.Description).ToArray()
        });
    }

    private static async Task<IResult> LoginAsync(
        Credentials request, UserManager<AppUser> users, SignInManager<AppUser> signIn,
        IPasswordHasher<AppUser> hasher, TokenService tokens, CancellationToken ct)
    {
        var password = request.Password ?? "";
        if (string.IsNullOrWhiteSpace(request.Email) || password.Length is 0 or > MaxPasswordLength)
            return InvalidCredentials();

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            hasher.VerifyHashedPassword(DummyUser, DummyHash, password);
            return InvalidCredentials();
        }

        // Wrong password and locked account get the same answer on purpose.
        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        return result.Succeeded
            ? Results.Ok(await tokens.StartSessionAsync(user.Id, ct))
            : InvalidCredentials();
    }

    private static async Task<IResult> RefreshAsync(RefreshRequest request, TokenService tokens, CancellationToken ct)
    {
        var response = string.IsNullOrEmpty(request.RefreshToken)
            ? null
            : await tokens.RefreshAsync(request.RefreshToken, ct);
        return response is null
            ? Results.Problem("Refresh token is invalid or expired.", statusCode: StatusCodes.Status401Unauthorized)
            : Results.Ok(response);
    }

    private static async Task<IResult> LogoutAsync(RefreshRequest request, TokenService tokens, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(request.RefreshToken)) await tokens.EndSessionAsync(request.RefreshToken, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(ClaimsPrincipal principal, CourtHubDbContext db, CancellationToken ct)
    {
        var userId = principal.GetUserId();
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.Email })
            .SingleOrDefaultAsync(ct);
        if (user is null) return Results.Unauthorized();

        var clubs = await db.ClubMemberships.AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.Club.Name)
            .Select(m => new { m.ClubId, m.Club.Name, Role = m.Role.ToString() })
            .ToListAsync(ct);
        return Results.Ok(new { user.Id, user.Email, Clubs = clubs });
    }

    private static IResult InvalidCredentials() =>
        Results.Problem("Email or password is incorrect.", statusCode: StatusCodes.Status401Unauthorized);

    private static IResult EmailTaken() =>
        Results.Problem("This email is already registered.", statusCode: StatusCodes.Status409Conflict);
}
