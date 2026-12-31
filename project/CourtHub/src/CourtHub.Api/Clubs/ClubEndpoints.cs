using System.Security.Claims;
using System.Text.RegularExpressions;
using CourtHub.Api.Auth;
using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Clubs;

// Deliberately has no owner field: the owner is always the authenticated caller.
public sealed record CreateClubRequest(string? Name, string? Slug, string? TimeZoneId);

public static partial class ClubEndpoints
{
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();

    public static void MapClubEndpoints(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/clubs", CreateAsync).RequireAuthorization();

    private static async Task<IResult> CreateAsync(
        CreateClubRequest request, ClaimsPrincipal principal, CourtHubDbContext db, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        var slug = request.Slug?.Trim() ?? "";
        var timeZoneId = request.TimeZoneId?.Trim() ?? "";

        var errors = new Dictionary<string, string[]>();
        if (name.Length is 0 or > 200) errors["name"] = ["Name must have 1 to 200 characters."];
        if (slug.Length is < 3 or > 100 || !SlugPattern().IsMatch(slug))
            errors["slug"] = ["Slug must have 3 to 100 characters: lowercase letters, digits and single hyphens."];
        // Web and mobile clients only understand IANA names, so Windows ids are refused.
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone) || !zone.HasIanaId)
            errors["timeZoneId"] = ["Time zone must be an IANA id such as Asia/Ho_Chi_Minh."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var club = new Club { Id = Guid.NewGuid(), Name = name, Slug = slug, TimeZoneId = timeZoneId };
        db.Clubs.Add(club);
        db.ClubMemberships.Add(new ClubMembership
        {
            ClubId = club.Id,
            UserId = principal.GetUserId(),
            Role = ClubRole.Owner
        });

        try
        {
            // A single SaveChanges is one transaction: a club can never exist without its owner.
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation("IX_Clubs_Slug"))
        {
            return Results.Problem("This slug is already taken.", statusCode: StatusCodes.Status409Conflict);
        }
        catch (DbUpdateException ex) when (ex.IsForeignKeyViolation("FK_ClubMemberships_Users_UserId"))
        {
            // The token is still valid but its user no longer exists.
            return Results.Unauthorized();
        }

        return Results.Created($"/api/clubs/{club.Id}", new
        {
            club.Id, club.Name, club.Slug, club.TimeZoneId, Role = nameof(ClubRole.Owner)
        });
    }
}
