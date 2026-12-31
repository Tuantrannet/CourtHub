using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CourtHub.Api.Auth;

public static class CurrentUser
{
    /// <summary>Id of the caller. Only valid on endpoints that require authorization.</summary>
    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? throw new InvalidOperationException("Authenticated principal has no sub claim."));
}
