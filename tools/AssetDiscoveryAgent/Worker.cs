using System.Runtime.Versioning;
using AssetDiscoveryAgent.Models;
using AssetDiscoveryAgent.Services;
using AssetDiscoveryAgent.Time;

namespace AssetDiscoveryAgent;

/// <summary>
/// Main loop:
/// full inventory (hardware + software) on startup and then every
/// <c>Agent:InventoryIntervalHours</c>, plus a lightweight monitoring heartbeat every
/// <c>Agent:HeartbeatIntervalMinutes</c>.
/// </summary>
/// <remarks>
/// The inventory cadence is measured from the injected clock rather than a timer count,
/// so a service restart does not reset the day — a machine rebooted every morning would
/// otherwise send a full scan on every boot.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _log;
    private readonly HardwareCollector _hardware;
    private readonly SoftwareCollector _software;
    private readonly MonitoringCollector _monitoring;
    private readonly ApiClient _api;
    private readonly IClock _clock;
    private readonly TimeSpan _heartbeatInterval;
    private readonly TimeSpan _inventoryInterval;

    private string? _biosSerial;
    private DateTime _lastInventoryUtc = DateTime.MinValue;

    /// <summary>Wires the collectors and reads the two cadence settings.</summary>
    /// <param name="log">Logger.</param>
    /// <param name="config">Application configuration.</param>
    /// <param name="hardware">WMI hardware collector.</param>
    /// <param name="software">Registry software collector.</param>
    /// <param name="monitoring">Live metrics collector.</param>
    /// <param name="api">Client for the AssetManagement API.</param>
    /// <param name="clock">Clock driving the inventory cadence.</param>
    public Worker(
        ILogger<Worker> log,
        IConfiguration config,
        HardwareCollector hardware,
        SoftwareCollector software,
        MonitoringCollector monitoring,
        ApiClient api,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(config);

        _log = log;
        _hardware = hardware;
        _software = software;
        _monitoring = monitoring;
        _api = api;
        _clock = clock;
        _heartbeatInterval = TimeSpan.FromMinutes(config.GetValue("Agent:HeartbeatIntervalMinutes", 5));
        _inventoryInterval = TimeSpan.FromHours(config.GetValue("Agent:InventoryIntervalHours", 24));
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.LogInformation(
            "AssetDiscoveryAgent starting. Heartbeat every {Heartbeat}, inventory every {Inventory}.",
            _heartbeatInterval,
            _inventoryInterval);

        using PeriodicTimer timer = new(_heartbeatInterval);

        // First cycle immediately on startup.
        await RunCycleAsync(stoppingToken).ConfigureAwait(false);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await RunCycleAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            _log.LogInformation("AssetDiscoveryAgent stopping.");
        }
    }

    private async Task RunCycleAsync(CancellationToken ct)
    {
        try
        {
            if (_clock.UtcNow - _lastInventoryUtc >= _inventoryInterval)
            {
                await SendInventoryAsync(ct).ConfigureAwait(false);
            }

            MonitoringSnapshot snapshot = _monitoring.Collect(_biosSerial);

            _log.LogInformation(
                "Heartbeat: CPU {Cpu}% | RAM {Ram}% | Uptime {Uptime}h",
                snapshot.CpuUsagePercent,
                snapshot.MemoryUsagePercent,
                snapshot.UptimeHours);

            await _api.SendHeartbeatAsync(snapshot, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One bad cycle must not stop the service: the next tick is minutes away and
            // a crashed agent looks identical to a stolen laptop on the stale-agent report.
            _log.LogError(ex, "Cycle failed - will retry next tick");
        }
    }

    private async Task SendInventoryAsync(CancellationToken ct)
    {
        _log.LogInformation("Collecting full inventory...");

        AssetInventory inventory = new() { CollectedAtUtc = _clock.UtcNow };

        _hardware.Collect(inventory);
        _software.Collect(inventory);
        _biosSerial = inventory.Hardware.BiosSerialNumber;

        _log.LogInformation(
            "Inventory: {Host} | {Make} {Model} | SN {Serial} | {Cpu} | {Ram} GB RAM | {SoftwareCount} apps",
            inventory.Hostname,
            inventory.Hardware.Manufacturer,
            inventory.Hardware.Model,
            inventory.Hardware.BiosSerialNumber,
            inventory.Hardware.ProcessorName,
            inventory.Hardware.TotalMemoryGB,
            inventory.Software.Count);

        await _api.SendInventoryAsync(inventory, ct).ConfigureAwait(false);

        // Stamped even when the post was queued offline: the payload is safe on disk and
        // rescanning every heartbeat while the network is down helps nobody.
        _lastInventoryUtc = _clock.UtcNow;
    }
}
