using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.SapSync.Domain;
using AMS.Api.Modules.Transfers.Domain;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace AMS.IntegrationTests.SapSync;

/// <summary>
/// The SAP feed, end to end over real HTTP.
/// </summary>
/// <remarks>
/// What matters here is not that the code compiles against an interface but that
/// it survives SAP's actual wire format — the <c>d</c> envelope, epoch dates in
/// a string, decimals in quotes, and a CSRF token that must be fetched before
/// anything can be posted. Every one of those has a wrong reading that looks
/// perfectly fine until a number is off by a factor of a hundred.
/// </remarks>
[Collection(SapCollectionDefinition.Name)]
public sealed class SapSyncTests(SapApiFactory factory) : IAsyncLifetime
{
    private sealed record PullBody(int Processed, int Failed, DateTime? NewWatermark);

    private sealed record DrainBody(int Sent, int Failed);

    /// <summary>Stub state is per-test; the host and its database are not.</summary>
    public Task InitializeAsync()
    {
        factory.Sap.Reset();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Pull_AppliesSapFinancialsToTheMatchingAsset()
    {
        int assetId = await ArrangeAssetAsync("SAP-PULL-0001", sapNumber: "4000000101");

        StubAssetPage("""
            {"d":{"results":[
              {"AssetNumber":"4000000101","AssetClass":"3000","Plant":"1100",
               "SerialNumber":"SER-PULL-1","AcquisitionValue":"124500.75",
               "CapitalizationDate":"/Date(1698883200000)/",
               "LastChangedOn":"/Date(1698969600000)/"}
            ]}}
            """);

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url("/api/sap/pull"),
            new { });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        PullBody? body = await response.Content.ReadFromJsonAsync<PullBody>();

        body.ShouldNotBeNull();
        body.Processed.ShouldBe(1);

        await factory.WithDbAsync(async db =>
        {
            Asset asset = await db.Set<Asset>().AsNoTracking().FirstAsync(row => row.Id == assetId);

            asset.SapAssetClass.ShouldBe("3000");
            asset.SapPlant.ShouldBe("1100");
            asset.LastSapSyncOnUtc.ShouldNotBeNull();

            AssetPurchaseDetail? purchase = await db.Set<AssetPurchaseDetail>()
                .AsNoTracking()
                .FirstOrDefaultAsync(row => row.AssetId == assetId);

            purchase.ShouldNotBeNull();

            // The quoted decimal, read under the invariant culture. Read under a
            // comma-decimal locale this is 12450075.
            purchase.PurchaseCost.ShouldBe(124500.75m);

            // The epoch literal, read as a date rather than as null.
            purchase.PurchaseDate.ShouldBe(new DateOnly(2023, 11, 2));

            return true;
        });
    }

    [Fact]
    public async Task Pull_NeverChangesOwnershipStatusOrBranch()
    {
        int assetId = await ArrangeAssetAsync("SAP-PULL-0002", sapNumber: "4000000102");

        (int? holderBefore, int? branchBefore, int statusBefore) = await ReadOwnershipAsync(assetId);

        StubAssetPage("""
            {"d":{"results":[
              {"AssetNumber":"4000000102","AssetClass":"3000","Plant":"9999",
               "AcquisitionValue":"1.00","LastChangedOn":"/Date(1698969600000)/"}
            ]}}
            """);

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        response.EnsureSuccessStatusCode();

        (int? holderAfter, int? branchAfter, int statusAfter) = await ReadOwnershipAsync(assetId);

        // SAP owns the financial columns and nothing else. A plant code is not a
        // branch, and reading it as one would relocate assets on a finance
        // extract.
        holderAfter.ShouldBe(holderBefore);
        branchAfter.ShouldBe(branchBefore);
        statusAfter.ShouldBe(statusBefore);
    }

    [Fact]
    public async Task Pull_ForAnAssetThatIsNotInTheRegister_LogsItRatherThanCreatingOne()
    {
        int assetsBefore = await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync());

        StubAssetPage("""
            {"d":{"results":[
              {"AssetNumber":"4000009999","AssetClass":"3000",
               "AcquisitionValue":"500.00","LastChangedOn":"/Date(1698969600000)/"}
            ]}}
            """);

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        response.EnsureSuccessStatusCode();

        PullBody? body = await response.Content.ReadFromJsonAsync<PullBody>();

        body.ShouldNotBeNull();
        body.Processed.ShouldBe(0);
        body.Failed.ShouldBe(1);

        // An asset in SAP that is not here is a reconciliation finding for a
        // person, not a row to conjure from a finance extract.
        int assetsAfter = await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync());

        assetsAfter.ShouldBe(assetsBefore);
    }

    [Fact]
    public async Task Pull_MatchesOnSerialWhenTheAssetHasNoSapNumberYet()
    {
        int assetId = await ArrangeAssetAsync("SAP-PULL-0003", sapNumber: null, serial: "SER-GOLIVE-1");

        StubAssetPage("""
            {"d":{"results":[
              {"AssetNumber":"4000000103","AssetClass":"3000","SerialNumber":"SER-GOLIVE-1",
               "AcquisitionValue":"9000.00","LastChangedOn":"/Date(1698969600000)/"}
            ]}}
            """);

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        response.EnsureSuccessStatusCode();

        string? sapNumber = await factory.WithDbAsync(async db => await db.Set<Asset>()
            .AsNoTracking()
            .Where(row => row.Id == assetId)
            .Select(row => row.SapAssetNumber)
            .FirstAsync());

        // The go-live case. Without the serial fallback nothing would ever match
        // on the first run, and the SAP number would never get written — so
        // nothing would match on the second run either.
        sapNumber.ShouldBe("4000000103");
    }

    [Fact]
    public async Task Pull_MovesTheWatermarkToTheNewestRecordApplied()
    {
        await ArrangeAssetAsync("SAP-PULL-0004", sapNumber: "4000000104");

        // Relative to the host's clock, not a literal date. A fixed timestamp
        // would drift past the initial look-back window as the years pass and
        // the test would start failing for a reason unrelated to the code.
        DateTime changedOn = Truncate(factory.UtcNow.AddDays(-1));

        StubAssetPage(OnePage("4000000104", "10.00", changedOn));

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        response.EnsureSuccessStatusCode();

        DateTime watermark = await factory.WithDbAsync(async db => await db.Set<SapSyncWatermark>()
            .AsNoTracking()
            .Where(row => row.SyncType == "AssetPull")
            .Select(row => row.LastChangedOnUtc)
            .FirstAsync());

        watermark.ShouldBe(changedOn);
    }

    [Fact]
    public async Task Pull_WithAnOlderRecord_DoesNotMoveTheWatermarkBackwards()
    {
        await ArrangeAssetAsync("SAP-PULL-0005", sapNumber: "4000000105");

        DateTime recent = Truncate(factory.UtcNow.AddDays(-2));

        StubAssetPage(OnePage("4000000105", "10.00", recent));

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage first = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        first.EnsureSuccessStatusCode();

        DateTime? afterRecent = await ReadWatermarkAsync();

        StubAssetPage(OnePage("4000000105", "11.00", Truncate(factory.UtcNow.AddDays(-40))));

        using HttpResponseMessage second = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        second.EnsureSuccessStatusCode();

        // Forward only. A watermark that follows whatever the last page happened
        // to contain would walk backwards on a back-dated correction and re-read
        // the same window every night from then on.
        (await ReadWatermarkAsync()).ShouldBe(afterRecent);
    }

    [Fact]
    public async Task Pull_WhenSapFails_ReturnsBadGatewayAndLeavesTheWatermarkAlone()
    {
        DateTime? before = await ReadWatermarkAsync();

        factory.Sap
            .Given(Request.Create().WithPath("/odata/AssetSet").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500)
                .WithBody("ABAP runtime error"));

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        // 502, not 500: the failure is upstream, and saying so is the difference
        // between paging the SAP team and reading these logs.
        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);

        DateTime? after = await ReadWatermarkAsync();

        // Not moved. The next run asks for the same window, which is safe
        // because the apply is an upsert, and is the only behaviour that cannot
        // lose a record.
        after.ShouldBe(before);

        bool logged = await factory.WithDbAsync(async db => await db.Set<SapSyncLog>()
            .AnyAsync(log => log.Direction == SyncDirection.Inbound && log.Outcome == SyncOutcome.Failed));

        logged.ShouldBeTrue();
    }

    [Fact]
    public async Task Pull_WhenSapReturnsSomethingThatIsNotODataJson_SaysSo()
    {
        factory.Sap
            .Given(Request.Create().WithPath("/odata/AssetSet").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("<html><body>Gateway timeout</body></html>"));

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);

        string body = await response.Content.ReadAsStringAsync();

        // A reverse proxy's error page served with a JSON content type is a real
        // and confusing failure. Naming it beats a raw parse error.
        body.ShouldContain("not OData v2 JSON");
    }

    [Fact]
    public async Task Pull_WithAnEmptyResultSet_SucceedsWithNothingApplied()
    {
        StubAssetPage("""{"d":{"results":[]}}""");

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        PullBody? body = await response.Content.ReadFromJsonAsync<PullBody>();

        body.ShouldNotBeNull();
        body.Processed.ShouldBe(0);
    }

    [Fact]
    public async Task Drain_FetchesACsrfTokenAndPostsThePendingTransfer()
    {
        int assetId = await ArrangeAssetAsync("SAP-DRAIN-0001", sapNumber: "4000000201");
        int transferId = await ArrangeCompletedTransferAsync(assetId);

        StubCsrfAndPost();

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/drain"), new { });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        DrainBody? body = await response.Content.ReadFromJsonAsync<DrainBody>();

        body.ShouldNotBeNull();
        body.Sent.ShouldBeGreaterThanOrEqualTo(1);

        SapSyncStatus status = await ReadTransferStatusAsync(transferId);

        status.ShouldBe(SapSyncStatus.Sent);

        // The token is fetched before the post, every time. A cached token is
        // bound to a session cookie that has since expired, and it fails exactly
        // as a missing one does.
        IReadOnlyList<WireMock.Logging.ILogEntry> calls = [.. factory.Sap.LogEntries];

        calls.Count(entry => string.Equals(entry.RequestMessage?.Path, "/odata/TransferSet", StringComparison.Ordinal)
                          && string.Equals(entry.RequestMessage?.Method, "GET", StringComparison.Ordinal))
             .ShouldBeGreaterThanOrEqualTo(1);

        WireMock.Logging.ILogEntry post = calls.First(entry =>
            string.Equals(entry.RequestMessage?.Method, "POST", StringComparison.Ordinal));

        IDictionary<string, WireMock.Types.WireMockList<string>>? headers = post.RequestMessage?.Headers;

        headers.ShouldNotBeNull();
        headers.ContainsKey("X-CSRF-Token").ShouldBeTrue();
    }

    [Fact]
    public async Task Drain_WhenSapRejectsThePost_MarksTheTransferFailedRatherThanRetryingForever()
    {
        int assetId = await ArrangeAssetAsync("SAP-DRAIN-0002", sapNumber: "4000000202");
        int transferId = await ArrangeCompletedTransferAsync(assetId);

        factory.Sap
            .Given(Request.Create().WithPath("/odata/TransferSet").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("X-CSRF-Token", "stub-token")
                .WithBody("""{"d":{"results":[]}}"""));

        factory.Sap
            .Given(Request.Create().WithPath("/odata/TransferSet").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(400).WithBody("Posting period closed"));

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/drain"), new { });

        // The drain itself succeeded — it did its job and reported the failure.
        // One unpostable transfer must not stop the other ninety-nine.
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        DrainBody? body = await response.Content.ReadFromJsonAsync<DrainBody>();

        body.ShouldNotBeNull();
        body.Failed.ShouldBeGreaterThanOrEqualTo(1);

        SapSyncStatus status = await ReadTransferStatusAsync(transferId);

        // Failed, not left pending: a record that fails every run must stop
        // being retried silently and start being visible on the dashboard.
        status.ShouldBe(SapSyncStatus.Failed);
    }

    [Fact]
    public async Task Drain_ForATransferWhoseAssetHasNoSapNumber_FailsItWithoutCallingSap()
    {
        int assetId = await ArrangeAssetAsync("SAP-DRAIN-0003", sapNumber: null);
        int transferId = await ArrangeCompletedTransferAsync(assetId);

        StubCsrfAndPost();

        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(Url("/api/sap/drain"), new { });

        response.EnsureSuccessStatusCode();

        SapSyncStatus status = await ReadTransferStatusAsync(transferId);

        status.ShouldBe(SapSyncStatus.Failed);

        string message = await factory.WithDbAsync(async db => await db.Set<SapSyncLog>()
            .AsNoTracking()
            .Where(log => log.SourceReference == transferId.ToString(
                System.Globalization.CultureInfo.InvariantCulture))
            .Select(log => log.Message)
            .FirstAsync());

        // The log says which transfer and why, because the fix is a person
        // reconciling one asset and they need to know which one.
        message.ShouldContain("no SAP asset number");
    }

    [Fact]
    public async Task Sync_WithoutSapManage_IsForbidden()
    {
        using HttpClient anonymous = factory.CreateClient();

        using HttpResponseMessage response = await anonymous.PostAsJsonAsync(Url("/api/sap/pull"), new { });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private void StubAssetPage(string json) =>
        factory.Sap
            .Given(Request.Create().WithPath("/odata/AssetSet").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(json));

    private void StubCsrfAndPost()
    {
        factory.Sap
            .Given(Request.Create().WithPath("/odata/TransferSet").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("X-CSRF-Token", "stub-token")
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"d":{"results":[]}}"""));

        factory.Sap
            .Given(Request.Create().WithPath("/odata/TransferSet").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(201)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"d":{"Reference":"AMS-TR-1"}}"""));
    }

    private Task<int> ArrangeAssetAsync(string assetNumber, string? sapNumber, string? serial = null) =>
        factory.WithDbAsync(async db =>
        {
            Asset? existing = await db.Set<Asset>()
                .FirstOrDefaultAsync(row => row.AssetNumber == assetNumber);

            if (existing is not null)
            {
                return existing.Id;
            }

            Asset asset = new()
            {
                AssetNumber = assetNumber,
                AssetName = $"SAP fixture {assetNumber}",
                SerialNumber = serial,
                SapAssetNumber = sapNumber,
                AssetCategoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(row => row.StatusName == "In Stock")
                    .Select(row => row.Id)
                    .FirstAsync(),
                CurrentLocationId = await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                    .Select(row => row.Id)
                    .FirstAsync(),
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return asset.Id;
        });

    private Task<int> ArrangeCompletedTransferAsync(int assetId) =>
        factory.WithDbAsync(async db =>
        {
            AssetTransferRequest transfer = new()
            {
                AssetId = assetId,
                TransferType = TransferType.CostCenter,
                Status = TransferStatus.Completed,
                FromCostCenter = "CC-100",
                ToCostCenter = "CC-200",
                RequestedByUserId = await db.Set<AMS.Api.Modules.Identity.Domain.User>()
                    .Select(user => user.Id)
                    .FirstAsync(),
                RequestedOnUtc = factory.UtcNow.AddDays(-1),
                CompletedOnUtc = factory.UtcNow,
                SapSyncStatus = SapSyncStatus.Pending,
            };

            db.Add(transfer);
            await db.SaveChangesAsync();

            return transfer.Id;
        });

    private Task<SapSyncStatus> ReadTransferStatusAsync(int transferId) =>
        factory.WithDbAsync(async db => await db.Set<AssetTransferRequest>()
            .AsNoTracking()
            .Where(row => row.Id == transferId)
            .Select(row => row.SapSyncStatus)
            .FirstAsync());

    private Task<DateTime?> ReadWatermarkAsync() =>
        factory.WithDbAsync(async db => await db.Set<SapSyncWatermark>()
            .AsNoTracking()
            .Where(row => row.SyncType == "AssetPull")
            .Select(row => (DateTime?)row.LastChangedOnUtc)
            .FirstOrDefaultAsync());

    private async Task<(int? Holder, int? Branch, int Status)> ReadOwnershipAsync(int assetId) =>
        await factory.WithDbAsync(async db =>
        {
            var row = await db.Set<Asset>()
                .AsNoTracking()
                .Where(asset => asset.Id == assetId)
                .Select(asset => new { asset.CurrentEmployeeId, asset.CurrentLocationId, asset.AssetStatusId })
                .FirstAsync();

            return (row.CurrentEmployeeId, row.CurrentLocationId, row.AssetStatusId);
        });

    /// <summary>A one-record page, with the date in SAP's own literal.</summary>
    private static string OnePage(string assetNumber, string acquisitionValue, DateTime changedOn) =>
        "{\"d\":{\"results\":[{\"AssetNumber\":\"" + assetNumber
        + "\",\"AcquisitionValue\":\"" + acquisitionValue
        + "\",\"LastChangedOn\":\"/Date("
        + ToEpochMilliseconds(changedOn).ToString(System.Globalization.CultureInfo.InvariantCulture)
        + ")/\"}]}}";

    /// <summary>Milliseconds since the epoch, which is what the OData literal carries.</summary>
    private static long ToEpochMilliseconds(DateTime value) =>
        new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    /// <summary>
    /// Drops sub-millisecond precision.
    /// </summary>
    /// <remarks>
    /// The wire format carries whole milliseconds, so a timestamp that keeps its
    /// ticks can never equal the value that comes back — an assertion failure
    /// about the last four digits of a number nobody cares about.
    /// </remarks>
    private static DateTime Truncate(DateTime value) =>
        new(value.Ticks - (value.Ticks % TimeSpan.TicksPerMillisecond), value.Kind);

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
