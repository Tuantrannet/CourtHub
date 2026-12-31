using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CourtHub.Api.Auth;

public static class AuthSetup
{
    public static void AddCourtHubAuth(this WebApplicationBuilder builder)
    {
        var jwt = JwtSettings.Load(builder.Configuration, builder.Environment);
        builder.Services.AddSingleton(jwt);
        builder.Services.AddScoped<TokenService>();
        builder.Services.AddScoped<PasswordLogin>();

        builder.Services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                // The email is the user name; its format is validated by the register endpoint.
                options.User.AllowedUserNameCharacters = string.Empty;
                // Length matters more than forced character classes.
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<CourtHubDbContext>()
            .AddSignInManager();

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = jwt.Key,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
            });
        builder.Services.AddScoped<IAuthorizationHandler, ClubRoleHandler>();
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(ClubPolicies.Member, p => p.RequireAuthenticatedUser()
                .AddRequirements(new ClubRoleRequirement(ClubRole.Owner, ClubRole.Staff)))
            .AddPolicy(ClubPolicies.Owner, p => p.RequireAuthenticatedUser()
                .AddRequirements(new ClubRoleRequirement(ClubRole.Owner)));
    }
}
