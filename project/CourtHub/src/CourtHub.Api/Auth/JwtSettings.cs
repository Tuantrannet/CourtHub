using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace CourtHub.Api.Auth;

public sealed record JwtSettings(string Issuer, string Audience, SymmetricSecurityKey Key)
{
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(14);
    private const int MinimumKeyBytes = 32;

    public static JwtSettings Load(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["Jwt:SigningKey"];
        byte[] key;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            key = Encoding.UTF8.GetBytes(configured);
            if (key.Length < MinimumKeyBytes)
                throw new InvalidOperationException($"Jwt:SigningKey must be at least {MinimumKeyBytes} bytes.");
        }
        else if (environment.IsDevelopment())
        {
            // Lets a fresh clone run without a secret; access tokens stop working after a restart.
            key = RandomNumberGenerator.GetBytes(64);
        }
        else
        {
            throw new InvalidOperationException("Missing Jwt:SigningKey (environment variable Jwt__SigningKey).");
        }

        return new JwtSettings(
            configuration["Jwt:Issuer"] ?? "courthub",
            configuration["Jwt:Audience"] ?? "courthub-clients",
            new SymmetricSecurityKey(key));
    }
}
