using AMS.DiscoveryAgent;
using AMS.DiscoveryAgent.Transport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AMS.AgentTests;

/// <summary>
/// The on-disk queue, which is what makes the agent survive a laptop.
/// </summary>
/// <remarks>
/// The machine spends the week off the corporate network, comes back for ten
/// minutes, and everything collected in between has to reach the server —
/// including across a reboot, which is why it is a directory and not a list in
/// memory.
/// </remarks>
public sealed class PendingSnapshotsTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "ams-agent-tests", Guid.NewGuid().ToString("N"));

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 30, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task AQueuedSnapshot_SurvivesOnDisk()
    {
        PendingSnapshots queue = Build();

        await queue.EnqueueAsync("""{"hostname":"BLR-LAP-1"}""", CancellationToken.None);

        // A different instance, standing in for the next process after a
        // reboot. Anything held in memory would be gone here.
        IReadOnlyList<string> pending = Build().Pending();

        pending.Count.ShouldBe(1);
        string? restored = await queue.ReadAsync(pending[0], CancellationToken.None);

        restored.ShouldNotBeNull();
        restored.ShouldContain("BLR-LAP-1");
    }

    [Fact]
    public async Task Pending_IsOldestFirst()
    {
        PendingSnapshots queue = Build();

        foreach (string host in new[] { "first", "second", "third" })
        {
            await queue.EnqueueAsync($$"""{"hostname":"{{host}}"}""", CancellationToken.None);

            // The name carries the ordering, so two snapshots in the same
            // millisecond would sort by their random suffix instead of by age.
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        List<string> order = [];

        foreach (string path in queue.Pending())
        {
            order.Add((await queue.ReadAsync(path, CancellationToken.None))!);
        }

        // The server applies snapshots in the order they arrive, so a queue
        // drained newest-first would leave the oldest reading as the current one.
        order[0].ShouldContain("first");
        order[2].ShouldContain("third");
    }

    [Fact]
    public async Task Remove_TakesASnapshotOutOfTheQueue()
    {
        PendingSnapshots queue = Build();

        await queue.EnqueueAsync("{}", CancellationToken.None);

        queue.Remove(queue.Pending()[0]);

        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public void Remove_OfSomethingAlreadyGone_DoesNotThrow()
    {
        PendingSnapshots queue = Build();

        // Two drains overlapping, or a file cleaned up by something else. The
        // intake is an upsert, so a duplicate costs a round trip rather than a
        // duplicate row — not worth crashing the service over.
        Should.NotThrow(() => queue.Remove(Path.Combine(_directory, "gone.snapshot.json")));
    }

    [Fact]
    public async Task Read_OfAnUnreadableFile_AnswersNullRatherThanThrowing()
    {
        PendingSnapshots queue = Build();

        await queue.EnqueueAsync("{}", CancellationToken.None);

        string path = queue.Pending()[0];

        using FileStream held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);

        // A partial write from a machine that lost power mid-save, or a file
        // another process is holding. The drain treats null as "discard" rather
        // than stopping the whole queue behind it.
        (await queue.ReadAsync(path, CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public async Task AFullQueue_DropsItsOldestRatherThanGrowing()
    {
        PendingSnapshots queue = Build(maxQueued: 3);

        for (int i = 0; i < 6; i++)
        {
            await queue.EnqueueAsync($$"""{"n":{{i}}}""", CancellationToken.None);
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        IReadOnlyList<string> pending = queue.Pending();

        // A laptop off the network for a month would otherwise accumulate
        // thirty snapshots of a machine that has not changed, on a disk the
        // agent does not own.
        pending.Count.ShouldBe(3);

        string newest = (await queue.ReadAsync(pending[^1], CancellationToken.None))!;

        // The newest is the one worth keeping: it describes the machine now.
        newest.ShouldContain("\"n\":5");
    }

    [Fact]
    public void Pending_BeforeAnythingIsWritten_IsEmpty()
    {
        // A fresh install. The directory does not exist yet, and asking must not
        // be the thing that fails on first run.
        Build().Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task Serialise_UsesTheNamesTheApiBindsTo()
    {
        PendingSnapshots queue = Build();

        string json = PendingSnapshots.Serialise(new { Hostname = "BLR-LAP-1", MemoryGb = 16 });

        await queue.EnqueueAsync(json, CancellationToken.None);

        // camelCase, because the API binds with web defaults. PascalCase would
        // bind to nothing and the server would record a snapshot of nulls
        // without complaining about any of it.
        json.ShouldContain("\"hostname\"");
        json.ShouldContain("\"memoryGb\"");
    }

    private PendingSnapshots Build(int maxQueued = 14) =>
        new(
            Options.Create(new AgentOptions
            {
                ApiKey = new string('k', 32),
                QueueDirectory = _directory,
                MaxQueuedSnapshots = maxQueued,
            }),
            _time,
            NullLogger<PendingSnapshots>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
