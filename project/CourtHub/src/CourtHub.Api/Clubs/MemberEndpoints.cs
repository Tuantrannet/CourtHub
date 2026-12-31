using CourtHub.Api.Auth;
using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Clubs;

// Deliberately has no role or club field: the club comes from the route and new members are always staff.
public sealed record AddStaffRequest(string? Email);
public sealed record MemberResponse(Guid UserId, string Email, string Role);

public static class MemberEndpoints
{
    public static void MapMemberManagementEndpoints(this IEndpointRouteBuilder app)
    {
        var members = app.MapGroup("/api/clubs/{clubId:guid}/manage/members").RequireAuthorization(ClubPolicies.Owner);
        members.MapGet("", ListAsync);
        members.MapPost("", AddStaffAsync);
        members.MapDelete("/{userId:guid}", RemoveStaffAsync);
    }

    private static async Task<IResult> ListAsync(Guid clubId, CourtHubDbContext db, CancellationToken ct) =>
        Results.Ok(await db.ClubMemberships.AsNoTracking()
            .Where(m => m.ClubId == clubId)
            .OrderBy(m => m.User.Email)
            .Select(m => new MemberResponse(m.UserId, m.User.Email!, m.Role.ToString()))
            .ToListAsync(ct));

    private static async Task<IResult> AddStaffAsync(
        Guid clubId, AddStaffRequest request, UserManager<AppUser> users, CourtHubDbContext db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["Email is required."] });

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
            return Results.Problem("No account uses this email. Ask them to register first.",
                statusCode: StatusCodes.Status404NotFound);

        db.ClubMemberships.Add(new ClubMembership { ClubId = clubId, UserId = user.Id, Role = ClubRole.Staff });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation("PK_ClubMemberships"))
        {
            // Also covers the owner: adding them again must never turn them into staff.
            return Results.Problem("This person is already a member of the club.",
                statusCode: StatusCodes.Status409Conflict);
        }
        return Results.Created($"/api/clubs/{clubId}/manage/members/{user.Id}",
            new MemberResponse(user.Id, user.Email!, nameof(ClubRole.Staff)));
    }

    private static async Task<IResult> RemoveStaffAsync(
        Guid clubId, Guid userId, CourtHubDbContext db, CancellationToken ct)
    {
        var membership = db.ClubMemberships.Where(m => m.ClubId == clubId && m.UserId == userId);

        // The role is part of the DELETE itself, so an owner can never be removed here.
        if (await membership.Where(m => m.Role == ClubRole.Staff).ExecuteDeleteAsync(ct) > 0)
            return Results.NoContent();

        return await membership.AnyAsync(ct)
            ? Results.Problem("The club owner cannot be removed.", statusCode: StatusCodes.Status409Conflict)
            : Results.Problem("This person is not a member of the club.", statusCode: StatusCodes.Status404NotFound);
    }
}
