using System.Net;
using AMS.DiscoveryAgent;
using AMS.DiscoveryAgent.Collection;
using AMS.DiscoveryAgent.Transport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AMS.AgentTests;

/// <summary>
/// What the agent does with each answer the server can give.
/// </summary>
/// <remarks>
/// The whole design rests on one distinction: "could not reach you" is worth
/// retrying and "I will not take this" is not. Confusing them either loses a
/// week of a laptop's inventory or posts the same rejected snapshot every day
/// until somebody notices the log volume.
/// </remarks>
public sealed class DrainBehaviourTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "ams-agent-tests", Guid.NewGuid().ToString("N"));

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 30, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task AnAcceptedSnapshot_LeavesTheQueue()
    {
        (InventoryWorker worker, PendingSnapshots queue, StubHandler handler) = Build(HttpStatusCode.OK);

        await worker.CollectAndSendAsync(CancellationToken.None);

        handler.Requests.Count.ShouldBe(1);
        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnUnreachableServer_LeavesTheSnapshotQueued()
    {
        (InventoryWorker worker, PendingSnapshots queue, _) = Build(throws: true);

        await worker.CollectAndSendAsync(CancellationToken.None);

        // The ordinary case for a laptop. Losing the snapshot here is losing the
        // machine's inventory for however long it stays off the network.
        queue.Pending().Count.ShouldBe(1);
    }

    [Fact]
    public async Task AQueuedSnapshot_GoesOutWhenTheServerComesBack()
    {
        (InventoryWorker worker, PendingSnapshots queue, StubHandler handler) = Build(throws: true);

        await worker.CollectAndSendAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromHours(24));
        await worker.CollectAndSendAsync(CancellationToken.None);

        queue.Pending().Count.ShouldBe(2);

        handler.Throws = false;
        handler.Status = HttpStatusCode.OK;

        // Only the attempts made once the server is reachable again.
        handler.Requests.Clear();

        await worker.DrainAsync(CancellationToken.None);

        // Both, oldest first. This is the ten minutes on the corporate network
        // that the whole queue exists for.
        handler.Requests.Count.ShouldBe(2);
        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task ARejectedSnapshot_IsDiscardedRatherThanRetriedForever()
    {
        (InventoryWorker worker, PendingSnapshots queue, _) = Build(HttpStatusCode.BadRequest);

        await worker.CollectAndSendAsync(CancellationToken.None);

        // The server will refuse it again tomorrow and every day after. Keeping
        // it is an agent that posts a bad snapshot until the disk fills.
        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task AServerError_IsTreatedAsWorthRetrying()
    {
        (InventoryWorker worker, PendingSnapshots queue, _) = Build(HttpStatusCode.InternalServerError);

        await worker.CollectAndSendAsync(CancellationToken.None);

        // A 500 is the server's problem, not the payload's. Discarding on it
        // would lose real inventory to a deployment that was mid-restart.
        queue.Pending().Count.ShouldBe(1);
    }

    [Fact]
    public async Task ARejectedKey_StopsTheSnapshotRatherThanQueueingBehindIt()
    {
        (InventoryWorker worker, PendingSnapshots queue, _) = Build(HttpStatusCode.Unauthorized);

        await worker.CollectAndSendAsync(CancellationToken.None);

        // Every agent in the batch is in the same position, and nothing will be
        // accepted from any of them until the key is reissued. Queueing would
        // build a backlog that is thrown away anyway.
        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task TheDrain_StopsAtTheFirstUnreachablePost()
    {
        (InventoryWorker worker, PendingSnapshots queue, StubHandler handler) = Build(throws: true);

        for (int i = 0; i < 3; i++)
        {
            await queue.EnqueueAsync($$"""{"n":{{i}}}""", CancellationToken.None);
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        handler.Requests.Clear();

        await worker.DrainAsync(CancellationToken.None);

        // If one post failed on connectivity the next twenty will too. Trying
        // each in turn is how a dead spot becomes a flat battery.
        handler.Requests.Count.ShouldBe(1);
        queue.Pending().Count.ShouldBe(3);
    }

    [Fact]
    public async Task ACollectionFailure_DoesNotBringDownTheAgent()
    {
        (InventoryWorker worker, PendingSnapshots queue, _) = Build(
            HttpStatusCode.OK,
            collector: new ThrowingCollector());

        // One unreadable WMI class must not stop the service. A crashed agent
        // reports nothing at all until somebody notices it is not running.
        await Should.NotThrowAsync(() => worker.CollectAndSendAsync(CancellationToken.None));

        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task TheApiKey_IsSentOnEveryPost()
    {
        (InventoryWorker worker, _, StubHandler handler) = Build(HttpStatusCode.OK);

        await worker.CollectAndSendAsync(CancellationToken.None);

        handler.Requests[0].Headers.GetValues(AmsClient.AgentApiKeyHeader)
            .ShouldContain(new string('k', 32));
    }

    [Fact]
    public async Task AHeartbeat_IsNeverQueued()
    {
        (_, PendingSnapshots queue, StubHandler handler) = Build(throws: true);

        HeartbeatWorker heartbeat = new(
            new StubHeartbeatCollector(),
            Client(handler),
            Options.Create(NewOptions()),
            NullLogger<HeartbeatWorker>.Instance);

        await heartbeat.SendOnceAsync(CancellationToken.None);

        // The asymmetry the whole design turns on. Replaying an hour-old
        // reading would write it into AssetHealth as though it were current,
        // clearing a low-disk alert that is still true.
        queue.Pending().ShouldBeEmpty();
    }

    private (InventoryWorker Worker, PendingSnapshots Queue, StubHandler Handler) Build(
        HttpStatusCode status = HttpStatusCode.OK,
        bool throws = false,
        IInventoryCollector? collector = null)
    {
        StubHandler handler = new() { Status = status, Throws = throws };

        AgentOptions options = NewOptions();

        PendingSnapshots queue = new(
            Options.Create(options),
            _time,
            NullLogger<PendingSnapshots>.Instance);

        InventoryWorker worker = new(
            collector ?? new StubInventoryCollector(),
            queue,
            Client(handler),
            Options.Create(options),
            NullLogger<InventoryWorker>.Instance);

        return (worker, queue, handler);
    }

    private AgentOptions NewOptions() => new()
    {
        ApiKey = new string('k', 32),
        QueueDirectory = _directory,
    };

    private AmsClient Client(StubHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost:1600") },
            Options.Create(NewOptions()),
            NullLogger<AmsClient>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public bool Throws { get; set; }

        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            // Recorded before the throw: what these tests count is attempts,
            // and an attempt that failed to connect is still an attempt.
            Requests.Add(request);

            if (Throws)
            {
                throw new HttpRequestException("No route to host.");
            }

            return Task.FromResult(new HttpResponseMessage(Status));
        }
    }

    private sealed class StubInventoryCollector : IInventoryCollector
    {
        public Task<InventorySnapshot> CollectAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new InventorySnapshot(
                "BLR-LAP-1", "JH9K2L3", "Dell", "Latitude 5440", "Laptop", "Core i7",
                16, 512, "Windows 11 Pro", "22631", "64-bit", "Defender",
                "00-11-22-33-44-55", "10.0.0.4", 94.5m, []));
    }

    private sealed class ThrowingCollector : IInventoryCollector
    {
        public Task<InventorySnapshot> CollectAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("WMI is not available.");
    }

    private sealed class StubHeartbeatCollector : IHeartbeatCollector
    {
        public Task<HeartbeatReading> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new HeartbeatReading("BLR-LAP-1", "JH9K2L3", 12m, 47m, 38m, 96, "fujitec\\suresh"));
    }
}
