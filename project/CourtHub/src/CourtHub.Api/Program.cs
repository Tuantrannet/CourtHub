using CourtHub.Api.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddDbContext<CourtHubDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("CourtHub")
        ?? throw new InvalidOperationException("Missing ConnectionStrings:CourtHub")));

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

// No mutation endpoints are exposed before authentication, tenant authorization,
// and the database-level booking overlap constraint are implemented.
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

app.Run();

