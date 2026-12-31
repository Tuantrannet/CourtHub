namespace CourtHub.Api.Domain;

public sealed class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    /// <summary>All tokens descending from one login share a family, so they can be revoked together.</summary>
    public Guid FamilyId { get; set; }

    /// <summary>SHA-256 of the token. The raw value is only ever returned to the client.</summary>
    public required string TokenHash { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
