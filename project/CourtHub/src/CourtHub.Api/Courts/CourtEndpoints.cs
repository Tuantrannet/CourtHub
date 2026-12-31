using CourtHub.Api.Auth;
using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Courts;

public sealed record CreateCourtRequest(string? Name);
public sealed record UpdateCourtRequest(string? Name, bool? IsActive);
public sealed record CourtResponse(Guid Id, Guid ClubId, string Name, bool IsActive);

public static class CourtEndpoints
{
    private const string UniqueNameIndex = "IX_Courts_ClubId_Name";
    private const string BookingForeignKey = "FK_Bookings_Courts_ClubId_CourtId";

    public static void MapCourtManagementEndpoints(this IEndpointRouteBuilder app)
    {
        // Every route here requires membership; changing courts additionally requires the owner role.
        var courts = app.MapGroup("/api/clubs/{clubId:guid}/manage/courts").RequireAuthorization(ClubPolicies.Member);
        courts.MapGet("", ListAsync);
        courts.MapGet("/{courtId:guid}", GetAsync);
        courts.MapPost("", CreateAsync).RequireAuthorization(ClubPolicies.Owner);
        courts.MapPut("/{courtId:guid}", UpdateAsync).RequireAuthorization(ClubPolicies.Owner);
        courts.MapDelete("/{courtId:guid}", DeleteAsync).RequireAuthorization(ClubPolicies.Owner);
    }

    // The only way these handlers reach courts: a court id from another club is simply not found.
    private static IQueryable<Court> CourtsOf(this CourtHubDbContext db, Guid clubId) =>
        db.Courts.Where(c => c.ClubId == clubId);

    private static async Task<IResult> ListAsync(Guid clubId, CourtHubDbContext db, CancellationToken ct) =>
        Results.Ok(await db.CourtsOf(clubId).AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CourtResponse(c.Id, c.ClubId, c.Name, c.IsActive))
            .ToListAsync(ct));

    private static async Task<IResult> GetAsync(Guid clubId, Guid courtId, CourtHubDbContext db, CancellationToken ct)
    {
        var court = await db.CourtsOf(clubId).AsNoTracking().SingleOrDefaultAsync(c => c.Id == courtId, ct);
        return court is null ? CourtNotFound() : Results.Ok(ToResponse(court));
    }

    private static async Task<IResult> CreateAsync(
        Guid clubId, CreateCourtRequest request, CourtHubDbContext db, CancellationToken ct)
    {
        if (!TryReadName(request.Name, out var name)) return InvalidName();

        var court = new Court { Id = Guid.NewGuid(), ClubId = clubId, Name = name };
        db.Courts.Add(court);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(UniqueNameIndex))
        {
            return NameTaken();
        }
        return Results.Created($"/api/clubs/{clubId}/manage/courts/{court.Id}", ToResponse(court));
    }

    private static async Task<IResult> UpdateAsync(
        Guid clubId, Guid courtId, UpdateCourtRequest request, CourtHubDbContext db, CancellationToken ct)
    {
        if (!TryReadName(request.Name, out var name)) return InvalidName();
        if (request.IsActive is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["isActive"] = ["isActive is required."] });

        var court = await db.CourtsOf(clubId).SingleOrDefaultAsync(c => c.Id == courtId, ct);
        if (court is null) return CourtNotFound();

        court.Name = name;
        court.IsActive = request.IsActive.Value;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(UniqueNameIndex))
        {
            return NameTaken();
        }
        return Results.Ok(ToResponse(court));
    }

    private static async Task<IResult> DeleteAsync(Guid clubId, Guid courtId, CourtHubDbContext db, CancellationToken ct)
    {
        var court = await db.CourtsOf(clubId).SingleOrDefaultAsync(c => c.Id == courtId, ct);
        if (court is null) return CourtNotFound();

        db.Courts.Remove(court);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsForeignKeyViolation(BookingForeignKey))
        {
            return Results.Problem(
                "This court has bookings and cannot be deleted. Set isActive to false instead.",
                statusCode: StatusCodes.Status409Conflict);
        }
        return Results.NoContent();
    }

    private static CourtResponse ToResponse(Court c) => new(c.Id, c.ClubId, c.Name, c.IsActive);

    private static bool TryReadName(string? value, out string name)
    {
        name = value?.Trim() ?? "";
        return name.Length is > 0 and <= 150;
    }

    private static IResult InvalidName() => Results.ValidationProblem(
        new Dictionary<string, string[]> { ["name"] = ["Name must have 1 to 150 characters."] });

    private static IResult NameTaken() => Results.Problem(
        "This club already has a court with that name.", statusCode: StatusCodes.Status409Conflict);

    private static IResult CourtNotFound() => Results.Problem(
        "Court not found in this club.", statusCode: StatusCodes.Status404NotFound);
}
