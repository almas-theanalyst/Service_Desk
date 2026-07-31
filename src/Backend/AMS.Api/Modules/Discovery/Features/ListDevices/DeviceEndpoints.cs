using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Discovery.Data;
using AMS.Api.Modules.Discovery.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Discovery.Features.ListDevices;

/// <summary>One monitored machine, with whatever is currently wrong with it.</summary>
public sealed record DeviceRow(
    int AssetId,
    string Hostname,
    string AssetNumber,
    decimal CpuPercent,
    decimal MemoryPercent,
    decimal SystemDrivePercent,
    int UptimeHours,
    string? LoggedInUser,
    DateTime LastSeenOnUtc,
    bool IsStale,
    IReadOnlyCollection<string> Alerts);

/// <summary>A machine awaiting an administrator's decision.</summary>
public sealed record DiscoveredDeviceRow(
    int Id,
    string Hostname,
    string? SerialNumber,
    string? OperatingSystem,
    string Status,
    DateTime LastSeenOnUtc);

/// <summary>A newly issued agent key. Shown once.</summary>
public sealed record IssuedKeyResponse(int Id, string KeyName, string PlaintextKey);

/// <summary>Device health, the unregistered queue, and agent key issuance.</summary>
internal static class DeviceEndpoints
{
    /// <summary>
    /// Days without a heartbeat before a machine is treated as possibly missing.
    /// A week absorbs annual leave and a long weekend; much less and every
    /// holiday fills the report with false positives nobody then reads.
    /// </summary>
    private const int StaleAfterDays = 7;

    /// <summary>Free space below this on the system drive stops Windows updating cleanly.</summary>
    private const decimal LowDiskThreshold = 90m;

    private const decimal HighMemoryThreshold = 85m;

    /// <summary>A month without a reboot means patches are staged but not applied.</summary>
    private const int LongUptimeHours = 24 * 30;

    public static RouteGroupBuilder MapDevices(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync)
             .RequireCapability(Capabilities.DeviceView)
             .WithName("ListDevices")
             .WithSummary("Monitored machines with their current health and alerts.");

        group.MapGet("/discovered", ListDiscoveredAsync)
             .RequireCapability(Capabilities.DeviceView)
             .WithName("ListDiscoveredDevices")
             .WithSummary("Machines the agent could not match, awaiting review.");

        group.MapPost("/discovered/{deviceId:int}/ignore", IgnoreAsync)
             .RequireCapability(Capabilities.DeviceManage)
             .WithName("IgnoreDiscoveredDevice")
             .WithSummary("Dismiss a discovered machine so it stops returning to the queue.");

        group.MapPost("/keys", IssueKeyAsync)
             .RequireCapability(Capabilities.DeviceManage)
             .WithName("IssueAgentKey")
             .WithSummary("Issue an agent API key. The plaintext is returned once.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<DeviceRow>>> ListAsync(
        AmsDbContext db,
        IAssetDescriptorReads assets,
        IClock clock,
        CancellationToken cancellationToken)
    {
        List<AssetHealth> health = await db.Set<AssetHealth>()
            .AsNoTracking()
            .OrderBy(row => row.Hostname)
            .Take(500)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([.. health.Select(row => row.AssetId)], cancellationToken)
            .ConfigureAwait(false);

        DateTime staleBefore = clock.UtcNow.AddDays(-StaleAfterDays);

        DeviceRow[] rows =
        [
            .. health.Select(row => new DeviceRow(
                row.AssetId,
                row.Hostname,
                descriptors.GetValueOrDefault(row.AssetId)?.AssetNumber ?? "—",
                row.CpuPercent,
                row.MemoryPercent,
                row.SystemDrivePercent,
                row.UptimeHours,
                row.LoggedInUser,
                row.LastSeenOnUtc,
                row.LastSeenOnUtc < staleBefore,
                BuildAlerts(row, staleBefore)))
        ];

        return TypedResults.Ok<IReadOnlyCollection<DeviceRow>>(rows);
    }

    /// <summary>
    /// The conditions worth telling somebody about.
    /// </summary>
    /// <remarks>
    /// Computed on read rather than stored. These thresholds get tuned — the
    /// first week of any rollout is spent discovering that the disk one is too
    /// noisy — and a stored flag would need every row rewritten to change one
    /// number.
    /// </remarks>
    private static List<string> BuildAlerts(AssetHealth health, DateTime staleBefore)
    {
        List<string> alerts = [];

        if (health.SystemDrivePercent >= LowDiskThreshold)
        {
            alerts.Add("Low disk");
        }

        if (health.MemoryPercent >= HighMemoryThreshold)
        {
            alerts.Add("High memory");
        }

        if (health.UptimeHours >= LongUptimeHours)
        {
            alerts.Add("No reboot in 30 days");
        }

        if (health.LastSeenOnUtc < staleBefore)
        {
            alerts.Add("Agent not reporting");
        }

        return alerts;
    }

    private static async Task<Ok<IReadOnlyCollection<DiscoveredDeviceRow>>> ListDiscoveredAsync(
        AmsDbContext db,
        CancellationToken cancellationToken,
        [FromQuery] bool pendingOnly = true)
    {
        IQueryable<DiscoveredDevice> query = db.Set<DiscoveredDevice>().AsNoTracking();

        if (pendingOnly)
        {
            query = query.Where(device => device.Status == DiscoveredDeviceStatus.Pending);
        }

        List<DiscoveredDeviceRow> rows = await query
            .OrderByDescending(device => device.LastSeenOnUtc)
            .Select(device => new DiscoveredDeviceRow(
                device.Id,
                device.Hostname,
                device.SerialNumber,
                device.OperatingSystem,
                device.Status.ToString(),
                device.LastSeenOnUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<DiscoveredDeviceRow>>(rows);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> IgnoreAsync(
        int deviceId,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        DiscoveredDevice? device = await db.Set<DiscoveredDevice>()
            .FirstOrDefaultAsync(candidate => candidate.Id == deviceId, cancellationToken)
            .ConfigureAwait(false);

        if (device is null)
        {
            return TypedResults.Problem("Device not found.", statusCode: StatusCodes.Status404NotFound);
        }

        device.Status = DiscoveredDeviceStatus.Ignored;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<IssuedKeyResponse>, ProblemHttpResult>> IssueKeyAsync(
        [FromBody] string keyName,
        AgentApiKeyAuthenticator authenticator,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(keyName))
        {
            return TypedResults.Problem(
                "Name the key after the rollout batch it is for.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        IssuedAgentKey issued = await authenticator
            .IssueAsync(keyName, cancellationToken)
            .ConfigureAwait(false);

        // The only time this value is ever readable. It is not recoverable
        // afterwards, and that is the point of storing only the hash.
        return TypedResults.Ok(new IssuedKeyResponse(issued.Id, issued.KeyName, issued.PlaintextKey));
    }
}
