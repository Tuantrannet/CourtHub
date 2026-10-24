using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Data;

public static class DevDataSeeder
{
    public static readonly Guid ClubBaDinhId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid ClubCauGiayId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static async Task SeedAsync(CourtHubDbContext db, ILogger logger, CancellationToken ct = default)
    {
        try
        {
            if (!await db.Database.CanConnectAsync(ct))
            {
                logger.LogWarning("Database is not reachable. Skipping development data seed.");
                return;
            }

            var strategy = db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);

                var changed = false;

                // CLB 1: Ba Đình
                if (!await db.Clubs.AnyAsync(c => c.Slug == "cau-long-ba-dinh" || c.Id == ClubBaDinhId, ct))
                {
                    var club1 = new Club
                    {
                        Id = ClubBaDinhId,
                        Name = "CLB Cầu Lông Ba Đình",
                        Slug = "cau-long-ba-dinh",
                        TimeZoneId = "SE Asia Standard Time",
                        IsActive = true,
                        Courts =
                        [
                            new Court { Id = Guid.NewGuid(), ClubId = ClubBaDinhId, Name = "Sân 1 (Yonex)", IsActive = true },
                            new Court { Id = Guid.NewGuid(), ClubId = ClubBaDinhId, Name = "Sân 2 (Yonex)", IsActive = true },
                            new Court { Id = Guid.NewGuid(), ClubId = ClubBaDinhId, Name = "Sân 3 (Victor)", IsActive = true }
                        ]
                    };

                    await db.Clubs.AddAsync(club1, ct);
                    changed = true;
                }

                // CLB 2: Cầu Giấy
                if (!await db.Clubs.AnyAsync(c => c.Slug == "cau-long-cau-giay" || c.Id == ClubCauGiayId, ct))
                {
                    var club2 = new Club
                    {
                        Id = ClubCauGiayId,
                        Name = "CLB Cầu Lông Cầu Giấy",
                        Slug = "cau-long-cau-giay",
                        TimeZoneId = "SE Asia Standard Time",
                        IsActive = true,
                        Courts =
                        [
                            new Court { Id = Guid.NewGuid(), ClubId = ClubCauGiayId, Name = "Sân A1", IsActive = true },
                            new Court { Id = Guid.NewGuid(), ClubId = ClubCauGiayId, Name = "Sân A2", IsActive = true }
                        ]
                    };

                    await db.Clubs.AddAsync(club2, ct);
                    changed = true;
                }

                if (changed)
                {
                    await db.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                    logger.LogInformation("Development seed completed successfully with 2 clubs and initial courts.");
                }
                else
                {
                    logger.LogInformation("Development seed data already exists. No changes made.");
                }
            });
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to apply development seed data.");
        }
    }
}
