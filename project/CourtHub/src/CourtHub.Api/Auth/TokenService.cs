using System.Security.Cryptography;
using System.Text;
using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CourtHub.Api.Auth;

public sealed record TokenResponse(string AccessToken, int ExpiresIn, string RefreshToken, string TokenType = "Bearer");

public sealed class TokenService(CourtHubDbContext db, JwtSettings jwt)
{
    public Task<TokenResponse> StartSessionAsync(Guid userId, CancellationToken ct) =>
        IssueAsync(userId, familyId: Guid.NewGuid(), ct);

    /// <summary>Exchanges a refresh token for a new pair. Returns null when the token is not usable.</summary>
    public async Task<TokenResponse?> RefreshAsync(string rawToken, CancellationToken ct)
    {
        var hash = Hash(rawToken);
        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // One conditional UPDATE decides the winner, so two concurrent requests cannot both consume the token.
        var consumed = await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null && t.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);

        var token = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null) return null;

        if (consumed == 0)
        {
            // An already used token came back: it may have been stolen, so end the whole session.
            if (token.RevokedAt is not null) await RevokeFamilyAsync(token.FamilyId, now, ct);
            await transaction.CommitAsync(ct);
            return null;
        }

        var response = await IssueAsync(token.UserId, token.FamilyId, ct);
        await transaction.CommitAsync(ct);
        return response;
    }

    public async Task EndSessionAsync(string rawToken, CancellationToken ct)
    {
        var hash = Hash(rawToken);
        var familyId = await db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId)
            .SingleOrDefaultAsync(ct);
        if (familyId is not null) await RevokeFamilyAsync(familyId.Value, DateTime.UtcNow, ct);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, DateTime now, CancellationToken ct) =>
        db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);

    private async Task<TokenResponse> IssueAsync(Guid userId, Guid familyId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var rawRefreshToken = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(rawRefreshToken),
            CreatedAt = now,
            ExpiresAt = now + JwtSettings.RefreshTokenLifetime
        });
        await db.SaveChangesAsync(ct);

        // Only the user id goes in: club roles are read from the database on every use (ADR-001).
        var accessToken = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + JwtSettings.AccessTokenLifetime,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = userId.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString()
            },
            SigningCredentials = new SigningCredentials(jwt.Key, SecurityAlgorithms.HmacSha256)
        });
        return new TokenResponse(accessToken, (int)JwtSettings.AccessTokenLifetime.TotalSeconds, rawRefreshToken);
    }

    // The token is 256 random bits, so a fast hash is enough here; passwords use Identity's slow hasher.
    private static string Hash(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
}
