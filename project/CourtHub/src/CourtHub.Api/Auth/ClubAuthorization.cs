using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Auth;

/// <summary>Policies for routes that contain {clubId}.</summary>
public static class ClubPolicies
{
    public const string Member = "club-member";
    public const string Owner = "club-owner";
}

public sealed record ClubRoleRequirement(params ClubRole[] AllowedRoles) : IAuthorizationRequirement;

/// <summary>
/// Looks up the caller's role in the club named by the route. It never reads a club id from the body,
/// and it succeeds only on a positive match, so a missing route value or membership means 403.
/// </summary>
public sealed class ClubRoleHandler(CourtHubDbContext db) : AuthorizationHandler<ClubRoleRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, ClubRoleRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || context.Resource is not HttpContext http
            || !Guid.TryParse(http.GetRouteValue("clubId") as string, out var clubId))
            return;

        var userId = context.User.GetUserId();
        var role = await db.ClubMemberships.AsNoTracking()
            .Where(m => m.ClubId == clubId && m.UserId == userId)
            .Select(m => (ClubRole?)m.Role)
            .SingleOrDefaultAsync(http.RequestAborted);

        if (role is not null && requirement.AllowedRoles.Contains(role.Value)) context.Succeed(requirement);
    }
}
