using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AMS.Api.Common.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AMS.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API over a real database for the integration suite.
/// </summary>
/// <remarks>
/// A real host, real routing, real authorisation middleware and real EF against
/// SQL LocalDB — not handler methods called directly. The interesting failures
/// in this system live in the pipeline: a capability policy that does not bind,
/// a filter attached to the wrong group, a unique index that only exists in the
/// model. None of those show up when a handler is invoked as a method.
/// <para>
/// One uniquely-named database per run, created by the application's own
/// migration and seeding path — so every run also re-tests that path, which is
/// the one nobody exercises until a deployment.
/// </para>
/// </remarks>
public sealed class AmsApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>Unique per run, so parallel runs and leftovers never collide.</summary>
    private string DatabaseName { get; } = $"AmsIntegration_{Guid.NewGuid():N}";

    /// <summary>
    /// Tokens are cached per user.
    /// </summary>
    /// <remarks>
    /// The credential endpoints carry a ten-per-minute rate limit, and under
    /// TestServer every request shares one partition. Signing in per test would
    /// exhaust that window and produce 429s that look like authentication
    /// failures — so each user signs in once and the suite reuses the token.
    /// </remarks>
    private readonly ConcurrentDictionary<string, string> _tokens = new(StringComparer.Ordinal);

    public string ConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True";

    /// <summary>Where uploads land for this run. Removed with the fixture.</summary>
    public string FileStorageRoot { get; } =
        Path.Combine(Path.GetTempPath(), "ams-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Development so migrations apply and the sample data seeds — the suite
        // asserts against that data, and it is the same path a developer gets.
        builder.UseEnvironment(Environments.Development);

        builder.UseSetting("ConnectionStrings:AssetManagement", ConnectionString);
        builder.UseSetting("Ams:SeedDevelopmentData", "true");

        // The credential rate limit is a real control and stays on in
        // production, but under TestServer every request shares one partition,
        // so the default ten-per-minute throttles the suite's own sign-ins and
        // the 429s look like authentication failures. Raised here; the limiter
        // itself is proven by CredentialRateLimitTests, which sets it low.
        builder.UseSetting("Ams:CredentialAttemptsPerMinute", "10000");
        builder.UseSetting(
            "Ams:Jwt:SigningKey",
            "integration-test-signing-key-not-used-anywhere-else");

        // Uploads go to a throwaway directory rather than the repository's own
        // App_Data, so a run that writes files does not leave them behind for
        // the next one to trip over.
        builder.UseSetting("Ams:FileStorageRoot", FileStorageRoot);
    }

    /// <summary>
    /// Forces the host to build, which runs migration and seeding.
    /// </summary>
    /// <remarks>
    /// Implemented explicitly: xunit's IAsyncLifetime returns Task while
    /// WebApplicationFactory's own DisposeAsync returns ValueTask, and the two
    /// cannot share a signature.
    /// </remarks>
    async Task IAsyncLifetime.InitializeAsync()
    {
        using HttpClient client = CreateClient();

        using HttpResponseMessage response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative))
            .ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
    }

    /// <summary>Drops the run's database, then disposes the host.</summary>
    /// <remarks>
    /// Dropped rather than left behind. A run that crashes still leaves one, and
    /// that is a deliberate trade — a leftover database is inspectable, which is
    /// worth more after a failure than tidiness is.
    /// </remarks>
    async Task IAsyncLifetime.DisposeAsync()
    {
        await using (AsyncServiceScope scope = Services.CreateAsyncScope())
        {
            AmsDbContext db = scope.ServiceProvider.GetRequiredService<AmsDbContext>();

            await db.Database.EnsureDeletedAsync().ConfigureAwait(false);
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>A client with no credentials. Everything it touches should refuse it.</summary>
    public HttpClient CreateAnonymousClient() => CreateClient();

    /// <summary>A client authenticated as the seeded SuperAdmin, who reaches every branch.</summary>
    public Task<HttpClient> CreateAdminClientAsync() =>
        CreateClientAsync("admin", "development-only");

    /// <summary>Signs in and returns a client carrying the bearer token.</summary>
    public async Task<HttpClient> CreateClientAsync(string username, string password)
    {
        string token = await GetTokenAsync(username, password).ConfigureAwait(false);

        HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task<string> GetTokenAsync(string username, string password)
    {
        if (_tokens.TryGetValue(username, out string? cached))
        {
            return cached;
        }

        using HttpClient client = CreateClient();

        using HttpResponseMessage response = await client
            .PostAsJsonAsync(new Uri("/api/identity/login", UriKind.Relative), new { username, password })
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Could not sign in as '{username}': {response.StatusCode}."));
        }

        SignInPayload? payload = await response.Content
            .ReadFromJsonAsync<SignInPayload>()
            .ConfigureAwait(false);

        string token = payload?.Token
            ?? throw new InvalidOperationException($"Sign-in for '{username}' returned no token.");

        _tokens[username] = token;

        return token;
    }

    /// <summary>
    /// The instant the host itself would use.
    /// </summary>
    /// <remarks>
    /// Resolved from the application's IClock rather than read from
    /// DateTime.UtcNow, which the analyzer bans here as well as in the API. A
    /// test computing a time-based code from its own clock would agree with the
    /// server only by coincidence.
    /// </remarks>
    public DateOnly Today
    {
        get
        {
            using IServiceScope scope = Services.CreateScope();

            return scope.ServiceProvider.GetRequiredService<AMS.Api.Common.Time.IClock>().Today;
        }
    }

    /// <summary>The clock the API is running on, for tests that compare against it.</summary>
    public DateTime UtcNow
    {
        get
        {
            using IServiceScope scope = Services.CreateScope();

            return scope.ServiceProvider.GetRequiredService<AMS.Api.Common.Time.IClock>().UtcNow;
        }
    }

    /// <summary>Runs work directly against the database, for arranging state a test needs.</summary>
    public async Task<TResult> WithDbAsync<TResult>(Func<AmsDbContext, Task<TResult>> work)
    {
        ArgumentNullException.ThrowIfNull(work);

        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        AmsDbContext db = scope.ServiceProvider.GetRequiredService<AmsDbContext>();

        return await work(db).ConfigureAwait(false);
    }

    /// <summary>Mirrors the sign-in response. Declared here so tests do not reach into the API's records.</summary>
    private sealed record SignInPayload(string Token, bool MfaRequired, string? ChallengeToken);
}

/// <summary>
/// Shares one host and one database across the whole suite.
/// </summary>
/// <remarks>
/// Applying twenty-odd migrations per test class would dominate the run time.
/// The cost is that tests share state, so anything that writes creates its own
/// rows with unique keys rather than mutating the seed — a test that renames a
/// seeded asset breaks whichever other test happens to run after it, and which
/// one that is changes between runs.
/// </remarks>
[CollectionDefinition(Name)]
public sealed class ApiCollectionDefinition : ICollectionFixture<AmsApiFactory>
{
    public const string Name = "AMS API";
}
