using CourtHub.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Data;

// IdentityUserContext rather than IdentityDbContext: roles belong to a club membership, not to the user.
public sealed class CourtHubDbContext(DbContextOptions<CourtHubDbContext> options)
    : IdentityUserContext<AppUser, Guid>(options)
{
    public const string UserEmailIndex = "IX_Users_NormalizedEmail";
    public const string UserNameIndex = "IX_Users_NormalizedUserName";
    public const string BookingOverlapConstraint = "EX_Bookings_NoOverlap";

    public DbSet<Club> Clubs => Set<Club>();
    public DbSet<Court> Courts => Set<Court>();
    public DbSet<ClubMembership> ClubMemberships => Set<ClubMembership>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<OpeningHours> OpeningHours => Set<OpeningHours>();
    public DbSet<PricingRule> PricingRules => Set<PricingRule>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Club>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.Slug).HasMaxLength(100).IsRequired();
            b.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
            b.HasIndex(x => x.Slug).IsUnique();
        });

        modelBuilder.Entity<Court>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.HasOne(x => x.Club).WithMany(x => x.Courts).HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.ClubId, x.Name }).IsUnique();
            // Tenant consistency for booking is enforced by the composite FK below.
            b.HasAlternateKey(x => new { x.ClubId, x.Id });
        });

        modelBuilder.Entity<AppUser>(b =>
        {
            b.ToTable("Users");
            b.Property(x => x.Email).HasMaxLength(320).IsRequired();
            b.Property(x => x.NormalizedEmail).HasMaxLength(320).IsRequired();
            b.Property(x => x.UserName).HasMaxLength(320).IsRequired();
            b.Property(x => x.NormalizedUserName).HasMaxLength(320).IsRequired();
            b.Property(x => x.PasswordHash).IsRequired();
            // Unique on the normalized value so A@x.vn and a@x.vn cannot both register.
            b.HasIndex(x => x.NormalizedEmail).IsUnique().HasDatabaseName(UserEmailIndex);
            b.HasIndex(x => x.NormalizedUserName).IsUnique().HasDatabaseName(UserNameIndex);
        });
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");

        modelBuilder.Entity<RefreshToken>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => x.FamilyId);
            b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClubMembership>(b =>
        {
            b.HasKey(x => new { x.ClubId, x.UserId });
            b.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<Booking>(b =>
        {
            b.HasKey(x => x.Id);
            b.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Court).WithMany().HasForeignKey(x => new { x.ClubId, x.CourtId })
                .HasPrincipalKey(x => new { x.ClubId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.PriceSnapshot).HasPrecision(12, 2);
            b.Property(x => x.StartAt).HasColumnType("timestamp with time zone");
            b.Property(x => x.EndAt).HasColumnType("timestamp with time zone");
            b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone");
            b.Property(x => x.HoldExpiresAt).HasColumnType("timestamp with time zone");
            b.ToTable(t => t.HasCheckConstraint("CK_Booking_Time", "\"StartAt\" < \"EndAt\""));
            b.HasIndex(x => new { x.ClubId, x.CourtId, x.StartAt });
            b.HasIndex(x => new { x.PlayerId, x.RequestId }).IsUnique();
            // Keeps the background worker cheap: only current holds are in this index.
            b.HasIndex(x => x.HoldExpiresAt).HasFilter("\"Status\" = 'Held'");
            // EF cannot model exclusion constraints, so BookingOverlapConstraint is created with SQL in the
            // PreventOverlappingBookings migration. It is what makes double booking impossible.
        });

        modelBuilder.Entity<OpeningHours>(b =>
        {
            b.HasKey(x => new { x.ClubId, x.Day });
            b.Property(x => x.Day).HasConversion<string>().HasMaxLength(9);
            b.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.Prices).WithOne().HasForeignKey(x => new { x.ClubId, x.Day }).OnDelete(DeleteBehavior.Cascade);
            b.ToTable(t => t.HasCheckConstraint("CK_OpeningHours_Range",
                "0 <= \"OpensAt\" AND \"OpensAt\" < \"ClosesAt\" AND \"ClosesAt\" <= 1440"));
        });

        modelBuilder.Entity<PricingRule>(b =>
        {
            b.HasKey(x => new { x.ClubId, x.Day, x.From });
            b.Property(x => x.Day).HasConversion<string>().HasMaxLength(9);
            b.Property(x => x.PricePerHour).HasPrecision(12, 2);
            b.ToTable(t =>
            {
                t.HasCheckConstraint("CK_PricingRules_Range", "0 <= \"From\" AND \"From\" < \"To\" AND \"To\" <= 1440");
                t.HasCheckConstraint("CK_PricingRules_Price", "\"PricePerHour\" >= 0");
            });
        });
    }
}

