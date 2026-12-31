using CourtHub.Api.Auth;
using CourtHub.Api.Clubs;
using CourtHub.Api.Courts;
using CourtHub.Api.Data;
using CourtHub.Api.Scheduling;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddDbContext<CourtHubDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("CourtHub")
        ?? throw new InvalidOperationException("Missing ConnectionStrings:CourtHub")));
builder.AddCourtHubAuth();

var app = builder.Build();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CourtHubDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    await DevDataSeeder.SeedAsync(db, logger);
}
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// No booking write endpoints are exposed before tenant authorization and the
// database-level booking overlap constraint are implemented and verified.
app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));

app.MapGet("/health/ready", async (CourtHubDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapGet("/api/clubs", async (CourtHubDbContext db, CancellationToken ct) =>
    await db.Clubs.AsNoTracking()
        .Where(c => c.IsActive)
        .OrderBy(c => c.Name)
        .Select(c => new { c.Id, c.Name, c.Slug, c.TimeZoneId })
        .ToListAsync(ct));

app.MapGet("/api/clubs/{clubId:guid}/courts",
    async (Guid clubId, CourtHubDbContext db, CancellationToken ct) =>
        await db.Courts.AsNoTracking()
            .Where(c => c.ClubId == clubId && c.IsActive && c.Club.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.ClubId, c.Name })
            .ToListAsync(ct));

app.MapAuthEndpoints();
app.MapWebAuthEndpoints();
app.MapClubEndpoints();
app.MapCourtManagementEndpoints();
app.MapMemberManagementEndpoints();
app.MapScheduleEndpoints();

app.Run();


// Lets the integration tests host the API.
public partial class Program;
