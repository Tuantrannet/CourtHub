using Microsoft.AspNetCore.Identity;

namespace CourtHub.Api.Domain;

public sealed class Club
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public required string TimeZoneId { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Court> Courts { get; set; } = [];
}

public sealed class Court
{
    public Guid Id { get; set; }
    public Guid ClubId { get; set; }
    public Club Club { get; set; } = null!;
    public required string Name { get; set; }
    public bool IsActive { get; set; } = true;
}

// Id, Email, PasswordHash and lockout fields come from ASP.NET Core Identity.
public sealed class AppUser : IdentityUser<Guid>;

public enum ClubRole { Owner, Staff }

public sealed class ClubMembership
{
    public Guid ClubId { get; set; }
    public Club Club { get; set; } = null!;
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public ClubRole Role { get; set; }
}

public enum BookingStatus { Held, Confirmed, Cancelled, Expired, Completed }

public sealed class Booking
{
    public Guid Id { get; set; }
    public Guid ClubId { get; set; }
    public Club Club { get; set; } = null!;
    public Guid CourtId { get; set; }
    public Court Court { get; set; } = null!;
    public Guid PlayerId { get; set; }
    public AppUser Player { get; set; } = null!;

    /// <summary>Client-chosen id that makes repeating a request harmless.</summary>
    public Guid? RequestId { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public DateTime? HoldExpiresAt { get; set; }
    public BookingStatus Status { get; set; }
    public decimal PriceSnapshot { get; set; }
    public DateTime CreatedAt { get; set; }
}

