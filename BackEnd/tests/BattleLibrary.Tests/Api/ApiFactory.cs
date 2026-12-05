using System.Net.Http.Headers;
using System.Net.Http.Json;
using BattleLibrary.Api.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Xunit;

namespace BattleLibrary.Tests.Api;

// The real API on a throwaway PostgreSQL container, migrated on startup.
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17").Build();
    private int _clients;

    // The first account, which is the instance admin.
    public HttpClient Admin { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();

        // The first account becomes admin; it opens sign-ups for the rest.
        Admin = await NewUserAsync();
        var open = await Admin.PutAsJsonAsync("/api/admin/settings", new UpdateSettingsRequest(true));
        open.EnsureSuccessStatusCode();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
        builder.UseSetting("Jwt:Issuer", "battle-library-tests");
        builder.UseSetting("Jwt:Audience", "battle-library-tests");
        builder.UseSetting("Jwt:Key", "integration-tests-signing-key-0123456789abcdef");
        builder.UseSetting("Axiom:Token", "");
        builder.UseSetting("Feedback:GitHubToken", "");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
    }

    // A fresh account and a client signed in as it. Each client gets its own
    // forwarded IP so the per-IP auth rate limit never trips.
    public async Task<HttpClient> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _clients);
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.{n / 65536 % 256}.{n / 256 % 256}.{n % 256}");

        var name = $"user{n}_{Guid.NewGuid():N}"[..20];
        var response = await client.PostAsJsonAsync(
            "/api/auth/register", new RegisterRequest(name, $"{name}@example.test", "integration-pass-1"));
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
