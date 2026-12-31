using CourtHub.Api.Domain;
using Microsoft.AspNetCore.Identity;

namespace CourtHub.Api.Auth;

/// <summary>Checks an email and password. Every kind of failure returns null, so callers cannot leak the reason.</summary>
public sealed class PasswordLogin(
    UserManager<AppUser> users, SignInManager<AppUser> signIn, IPasswordHasher<AppUser> hasher)
{
    public const int MaxPasswordLength = 128;

    // Verified against when the email is unknown, so response time does not reveal which emails exist.
    private static readonly AppUser DummyUser = new();
    private static readonly string DummyHash =
        new PasswordHasher<AppUser>().HashPassword(DummyUser, Guid.NewGuid().ToString());

    public async Task<AppUser?> VerifyAsync(Credentials request)
    {
        var password = request.Password ?? "";
        if (string.IsNullOrWhiteSpace(request.Email) || password.Length is 0 or > MaxPasswordLength) return null;

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            hasher.VerifyHashedPassword(DummyUser, DummyHash, password);
            return null;
        }

        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        return result.Succeeded ? user : null;
    }
}
