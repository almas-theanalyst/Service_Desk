using System.Text.Json;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Discovery.Data;
using AMS.Api.Modules.Discovery.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Discovery.Features.AgentIntake;

/// <summary>One installed application, as the agent found it in the registry.</summary>
public sealed record InstalledSoftwareEntry(string Name, string? Version, string? Publisher);

/// <summary>A full inventory snapshot from one machine.</summary>
public sealed record AgentInventoryRequest(
    string Hostname,
    string? BiosSerialNumber,
    string? Manufacturer,
    string? Model,
    string? ChassisType,
    string? Processor,
    int? MemoryGb,
    int? StorageGb,
    string? OperatingSystem,
    string? OperatingSystemBuild,
    string? Architecture,
    string? Antivirus,
    string? MacAddress,
    string? IpAddress,
    decimal? BatteryHealthPercent,
    IReadOnlyCollection<InstalledSoftwareEntry>? InstalledSoftware);

/// <summary>A lightweight liveness and load reading.</summary>
public sealed record AgentHeartbeatRequest(
    string Hostname,
    string? BiosSerialNumber,
    decimal CpuPercent,
    decimal MemoryPercent,
    decimal SystemDrivePercent,
    int UptimeHours,
    string? LoggedInUser);

/// <summary>What the agent is told about its own submission.</summary>
public sealed record AgentIntakeResponse(bool Matched, int? AssetId, string Outcome);

/// <summary>
/// The two endpoints the discovery agents post to.
/// </summary>
/// <remarks>
/// Agent data is advisory. These endpoints update technical specification and
/// health, and they never change ownership, status, branch or anything
/// financial. A machine that matches no asset goes to the review queue and is
/// not created — automatic creation from network discovery produces a registry
/// full of plausible duplicates, and a registry nobody trusts is the same as no
/// registry at all.
/// </remarks>
internal static class AgentIntakeEndpoints
{
    public static RouteGroupBuilder MapAgentIntake(this RouteGroupBuilder group)
    {
        group.MapPost("/inventory", InventoryAsync)
             .AllowAnonymous()
             .AddEndpointFilter<AgentApiKeyFilter>()
             .WithName("PostAgentInventory")
             .WithSummary("Full hardware and software snapshot from one machine.");

        group.MapPost("/heartbeat", HeartbeatAsync)
             .AllowAnonymous()
             .AddEndpointFilter<AgentApiKeyFilter>()
             .WithName("PostAgentHeartbeat")
             .WithSummary("Live health metrics from one machine.");

        return group;
    }

    private static async Task<Ok<AgentIntakeResponse>> InventoryAsync(
        [FromBody] AgentInventoryRequest request,
        AmsDbContext db,
        IAssetInventoryWrites inventory,
        IClock clock,
        CancellationToken cancellationToken)
    {
        int? assetId = await inventory
            .MatchAsync(request.BiosSerialNumber, request.Hostname, cancellationToken)
            .ConfigureAwait(false);

        if (assetId is null)
        {
            await QueueForReviewAsync(request, db, clock, cancellationToken).ConfigureAwait(false);

            return TypedResults.Ok(new AgentIntakeResponse(
                false,
                null,
                "No matching asset. Queued for administrator review."));
        }

        await inventory.ApplyAsync(
            assetId.Value,
            new AssetInventorySnapshot(
                request.Hostname,
                request.Manufacturer,
                request.Model,
                request.ChassisType,
                request.Processor,
                request.MemoryGb,
                request.StorageGb,
                request.OperatingSystem,
                request.OperatingSystemBuild,
                request.Architecture,
                request.Antivirus,
                request.MacAddress,
                request.IpAddress),
            cancellationToken).ConfigureAwait(false);

        await ApplySoftwareAsync(assetId.Value, request, db, clock, cancellationToken).ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new AgentIntakeResponse(true, assetId, "Inventory applied."));
    }

    private static async Task<Ok<AgentIntakeResponse>> HeartbeatAsync(
        [FromBody] AgentHeartbeatRequest request,
        AmsDbContext db,
        IAssetInventoryWrites inventory,
        IClock clock,
        CancellationToken cancellationToken)
    {
        int? assetId = await inventory
            .MatchAsync(request.BiosSerialNumber, request.Hostname, cancellationToken)
            .ConfigureAwait(false);

        if (assetId is null)
        {
            // Heartbeats from unknown machines are dropped rather than queued.
            // The inventory post already creates the review row, and a heartbeat
            // every five minutes would otherwise rewrite it constantly while
            // carrying almost none of the detail a reviewer needs.
            return TypedResults.Ok(new AgentIntakeResponse(false, null, "No matching asset."));
        }

        AssetHealth? health = await db.Set<AssetHealth>()
            .FirstOrDefaultAsync(existing => existing.AssetId == assetId.Value, cancellationToken)
            .ConfigureAwait(false);

        if (health is null)
        {
            health = new AssetHealth { AssetId = assetId.Value };
            db.Add(health);
        }

        health.Hostname = request.Hostname;
        health.CpuPercent = request.CpuPercent;
        health.MemoryPercent = request.MemoryPercent;
        health.SystemDrivePercent = request.SystemDrivePercent;
        health.UptimeHours = request.UptimeHours;
        health.LoggedInUser = request.LoggedInUser;
        health.LastSeenOnUtc = clock.UtcNow;

        db.Add(new AssetHealthHistory
        {
            AssetId = assetId.Value,
            CpuPercent = request.CpuPercent,
            MemoryPercent = request.MemoryPercent,
            SystemDrivePercent = request.SystemDrivePercent,
            CapturedOnUtc = clock.UtcNow,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new AgentIntakeResponse(true, assetId, "Heartbeat recorded."));
    }

    /// <summary>Upserts the review-queue row for a machine that matched nothing.</summary>
    private static async Task QueueForReviewAsync(
        AgentInventoryRequest request,
        AmsDbContext db,
        IClock clock,
        CancellationToken cancellationToken)
    {
        DiscoveredDevice? existing = await db.Set<DiscoveredDevice>()
            .FirstOrDefaultAsync(
                device => device.Hostname == request.Hostname
                       && device.SerialNumber == request.BiosSerialNumber,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            // Already reviewed and dismissed — do not resurrect it into the
            // queue every morning. An administrator said no once.
            if (existing.Status == DiscoveredDeviceStatus.Pending)
            {
                existing.LastSeenOnUtc = clock.UtcNow;
                existing.RawPayloadJson = JsonSerializer.Serialize(request);
            }
            else
            {
                existing.LastSeenOnUtc = clock.UtcNow;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return;
        }

        db.Add(new DiscoveredDevice
        {
            Hostname = request.Hostname,
            SerialNumber = request.BiosSerialNumber,
            Manufacturer = request.Manufacturer,
            Model = request.Model,
            OperatingSystem = request.OperatingSystem,
            MacAddress = request.MacAddress,
            RawPayloadJson = JsonSerializer.Serialize(request),
            Status = DiscoveredDeviceStatus.Pending,
            FirstSeenOnUtc = clock.UtcNow,
            LastSeenOnUtc = clock.UtcNow,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reconciles the installed-software list: upsert what is present, mark what
    /// has gone as removed rather than deleting it.
    /// </summary>
    private static async Task ApplySoftwareAsync(
        int assetId,
        AgentInventoryRequest request,
        AmsDbContext db,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (request.InstalledSoftware is not { Count: > 0 })
        {
            return;
        }

        List<AssetInstalledSoftware> known = await db.Set<AssetInstalledSoftware>()
            .Where(software => software.AssetId == assetId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        HashSet<string> reported = new(StringComparer.OrdinalIgnoreCase);

        foreach (InstalledSoftwareEntry entry in request.InstalledSoftware)
        {
            reported.Add($"{entry.Name}|{entry.Version}");

            AssetInstalledSoftware? match = known.FirstOrDefault(software =>
                string.Equals(software.SoftwareName, entry.Name, StringComparison.OrdinalIgnoreCase)
                && string.Equals(software.Version, entry.Version, StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                db.Add(new AssetInstalledSoftware
                {
                    AssetId = assetId,
                    SoftwareName = entry.Name,
                    Version = entry.Version,
                    Publisher = entry.Publisher,
                    FirstSeenOnUtc = clock.UtcNow,
                    LastSeenOnUtc = clock.UtcNow,
                });
            }
            else
            {
                match.LastSeenOnUtc = clock.UtcNow;
                match.IsRemoved = false;
            }
        }

        // Marked, not deleted: "when did that licence leave this machine" is a
        // question the compliance report has to be able to answer.
        foreach (AssetInstalledSoftware missing in known.Where(software =>
                     !software.IsRemoved && !reported.Contains($"{software.SoftwareName}|{software.Version}")))
        {
            missing.IsRemoved = true;
        }
    }
}
