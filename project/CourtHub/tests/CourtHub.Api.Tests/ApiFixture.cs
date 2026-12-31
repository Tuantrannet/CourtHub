using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CourtHub.Api.Auth;
using CourtHub.Api.Clubs;
using CourtHub.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace CourtHub.Api.Tests;

public sealed record Person(HttpClient Client, Guid UserId, string Email);

/// <summary>
/// Hosts the API on a throwaway PostgreSQL database built from the real migrations.
/// Point COURTHUB_TEST_CONNECTION at another server if needed; the role must be allowed to create databases.
/// </summary>
public sealed class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SigningKey = "test-only-signing-key-0123456789-abcdef";
    public const string Password = "correct horse battery";

    private readonly string _connectionString = new NpgsqlConnectionStringBuilder(
        Environment.GetEnvironmentVariable("COURTHUB_TEST_CONNECTION")
        ?? "Host=localhost;Port=5432;Username=courthub;Password=local_dev_only")
    {
        Database = $"courthub_test_{Guid.NewGuid():N}"
    }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:CourtHub", _connectionString);
        builder.UseSetting("Jwt:SigningKey", SigningKey);
    }

    public Task InitializeAsync() => WithDbAsync(async db =>
    {
        await db.Database.MigrateAsync();
        return true;
    });

    async Task IAsyncLifetime.DisposeAsync()
    {
        await WithDbAsync(db => db.Database.EnsureDeletedAsync());
        await base.DisposeAsync();
    }

    public async Task<T> WithDbAsync<T>(Func<CourtHubDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<CourtHubDbContext>());
    }

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@example.test";

    public async Task<TokenResponse> RegisterAndLoginAsync(string? email = null)
    {
        var client = CreateClient();
        var credentials = new Credentials(email ?? NewEmail(), Password);
        (await client.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        return (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    public async Task<Person> SignInAsync()
    {
        var email = NewEmail();
        var client = CreateClient((await RegisterAndLoginAsync(email)).AccessToken);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        return new Person(client, me.GetProperty("id").GetGuid(), email);
    }

    public static async Task<Guid> CreateClubAsync(Person owner)
    {
        var response = await owner.Client.PostAsJsonAsync("/api/clubs",
            new CreateClubRequest("CLB Thử", $"clb-{Guid.NewGuid():N}", "Asia/Ho_Chi_Minh"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    /// <summary>Builds an access token directly, for cases the login endpoint would never produce.</summary>
    public static string CreateAccessToken(Guid userId, DateTime expires, string signingKey = SigningKey) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "courthub",
            Audience = "courthub-clients",
            NotBefore = expires.AddMinutes(-15),
            IssuedAt = expires.AddMinutes(-15),
            Expires = expires,
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString() },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256)
        });

    public HttpClient CreateClient(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }
}
