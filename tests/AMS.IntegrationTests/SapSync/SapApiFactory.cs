using System.Net.Http.Headers;
using System.Net.Http.Json;
using AMS.Api.Common.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WireMock.Server;

namespace AMS.IntegrationTests.SapSync;

/// <summary>
/// Hosts the API with the SAP integration switched on and pointed at a stub.
/// </summary>
/// <remarks>
/// A separate host from the main suite's because the SAP base address is only
/// known once the stub has bound a port, and because these tests want the
/// integration <em>enabled</em> — everywhere else it is off, which is the right
/// default for a system nobody has given credentials to.
/// <para>
/// The stub is a real HTTP server, not a mocked <c>HttpMessageHandler</c>. What
/// is being tested is the wire format: the OData envelope, the date literal, the
/// quoted decimals, the CSRF handshake. A mocked handler would let all four be
/// wrong and still pass.
/// </para>
/// </remarks>
public sealed class SapApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private string DatabaseName { get; } = $"AmsSap_{Guid.NewGuid():N}";

    /// <summary>The stub standing in for SAP Gateway.</summary>
    public WireMockServer Sap { get; } = WireMockServer.Start();

    public string ConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:AssetManagement", ConnectionString);
        builder.UseSetting("Ams:SeedDevelopmentData", "true");
        builder.UseSetting("Ams:CredentialAttemptsPerMinute", "10000");
        builder.UseSetting("Ams:Jwt:SigningKey", "integration-test-signing-key-not-used-anywhere-else");

        builder.UseSetting("Sap:Enabled", "true");
        builder.UseSetting("Sap:BaseUrl", Sap.Urls[0]);
        builder.UseSetting("Sap:AssetServicePath", "odata/AssetSet");
        builder.UseSetting("Sap:TransferServicePath", "odata/TransferSet");
        builder.UseSetting("Sap:Username", "stub");
        builder.UseSetting("Sap:Password", "stub");
        builder.UseSetting("Sap:PageSize", "2");
        builder.UseSetting("Sap:InitialLookbackDays", "30");
    }

    async Task IAsyncLifetime.InitializeAsync()
    {
        using HttpClient client = CreateClient();

        using HttpResponseMessage response = await client
            .GetAsync(new Uri("/health/ready", UriKind.Relative))
            .ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        Sap.Stop();
        Sap.Dispose();

        await using (AsyncServiceScope scope = Services.CreateAsyncScope())
        {
            AmsDbContext db = scope.ServiceProvider.GetRequiredService<AmsDbContext>();

            await db.Database.EnsureDeletedAsync().ConfigureAwait(false);
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>A client signed in as the seeded administrator.</summary>
    public async Task<HttpClient> CreateAdminClientAsync()
    {
        HttpClient client = CreateClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            new Uri("/api/identity/login", UriKind.Relative),
            new { username = "admin", password = "development-only" }).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();

        SignInBody? body = await response.Content.ReadFromJsonAsync<SignInBody>().ConfigureAwait(false);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.Token);

        return client;
    }

    /// <summary>Runs work against the host's own database.</summary>
    public async Task<TResult> WithDbAsync<TResult>(Func<AmsDbContext, Task<TResult>> work)
    {
        ArgumentNullException.ThrowIfNull(work);

        await using AsyncServiceScope scope = Services.CreateAsyncScope();

        AmsDbContext db = scope.ServiceProvider.GetRequiredService<AmsDbContext>();

        return await work(db).ConfigureAwait(false);
    }

    /// <summary>The host's clock, because ambient time is banned in tests too.</summary>
    public DateTime UtcNow
    {
        get
        {
            using IServiceScope scope = Services.CreateScope();

            return scope.ServiceProvider.GetRequiredService<AMS.Api.Common.Time.IClock>().UtcNow;
        }
    }

    private sealed record SignInBody(string Token);
}

/// <summary>One SAP host for the whole SAP suite.</summary>
[CollectionDefinition(Name)]
public sealed class SapCollectionDefinition : ICollectionFixture<SapApiFactory>
{
    public const string Name = "sap-api";
}
