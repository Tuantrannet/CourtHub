using System.Net.Http.Headers;
using System.Net.Http.Json;
using CourtHub.Api.Auth;
using CourtHub.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CourtHub.Api.Tests;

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

    public HttpClient CreateClient(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }
}
