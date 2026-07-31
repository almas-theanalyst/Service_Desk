using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Data;

/// <summary>Implements the agent inventory port.</summary>
internal sealed class AssetInventoryWrites(AmsDbContext db, IClock clock) : IAssetInventoryWrites
{
    public async Task<int?> MatchAsync(
        string? biosSerialNumber,
        string hostname,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(biosSerialNumber))
        {
            int? bySerial = await db.Set<Asset>()
                .Where(asset => asset.SerialNumber == biosSerialNumber)
                .Select(asset => (int?)asset.Id)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (bySerial is not null)
            {
                return bySerial;
            }
        }

        if (string.IsNullOrWhiteSpace(hostname))
        {
            return null;
        }

        // Hostname is the fallback and only that. It is a convention people
        // break — two machines rebuilt from the same image arrive with the same
        // name — so a hostname that matches more than one asset matches none,
        // rather than picking one and being confidently wrong.
        List<int> byHostname = await db.Set<Asset>()
            .Where(asset => asset.Hostname == hostname)
            .Select(asset => asset.Id)
            .Take(2)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return byHostname.Count == 1 ? byHostname[0] : null;
    }

    public async Task ApplyAsync(
        int assetId,
        AssetInventorySnapshot snapshot,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        Asset? asset = await db.Set<Asset>()
            .FirstOrDefaultAsync(candidate => candidate.Id == assetId, cancellationToken)
            .ConfigureAwait(false);

        if (asset is null)
        {
            return;
        }

        // The hostname is the one field on the asset row itself that the agent
        // owns — it is how the machine identifies itself, and nothing else in
        // the system sets it.
        asset.Hostname = snapshot.Hostname;

        AssetHardwareDetail? hardware = await db.Set<AssetHardwareDetail>()
            .FirstOrDefaultAsync(detail => detail.AssetId == assetId, cancellationToken)
            .ConfigureAwait(false);

        if (hardware is null)
        {
            hardware = new AssetHardwareDetail { AssetId = assetId };
            db.Add(hardware);
        }

        // Only overwrite what the agent actually reported. A collector that
        // failed to read one value sends null, and letting that null erase a
        // figure an administrator typed in would make the agent destructive.
        hardware.Make = snapshot.Manufacturer ?? hardware.Make;
        hardware.Model = snapshot.Model ?? hardware.Model;
        hardware.ChassisType = snapshot.ChassisType ?? hardware.ChassisType;
        hardware.Processor = snapshot.Processor ?? hardware.Processor;
        hardware.MemoryGb = snapshot.MemoryGb ?? hardware.MemoryGb;
        hardware.StorageGb = snapshot.StorageGb ?? hardware.StorageGb;
        hardware.MacAddress = snapshot.MacAddress ?? hardware.MacAddress;
        hardware.IpAddress = snapshot.IpAddress ?? hardware.IpAddress;

        AssetSoftwareDetail? software = await db.Set<AssetSoftwareDetail>()
            .FirstOrDefaultAsync(detail => detail.AssetId == assetId, cancellationToken)
            .ConfigureAwait(false);

        if (software is null)
        {
            software = new AssetSoftwareDetail { AssetId = assetId };
            db.Add(software);
        }

        software.OperatingSystem = snapshot.OperatingSystem ?? software.OperatingSystem;
        software.OperatingSystemBuild = snapshot.OperatingSystemBuild ?? software.OperatingSystemBuild;
        software.Architecture = snapshot.Architecture ?? software.Architecture;
        software.Antivirus = snapshot.Antivirus ?? software.Antivirus;

        db.Add(new AssetEvent
        {
            AssetId = assetId,
            EventType = "AgentInventory",
            Description = $"Inventory reported by {snapshot.Hostname}",
            EventOnUtc = clock.UtcNow,
            PerformedBy = "discovery-agent",
        });
    }

    public async Task AdoptIdentityAsync(
        int assetId,
        string? serialNumber,
        string hostname,
        CancellationToken cancellationToken)
    {
        Asset? asset = await db.Set<Asset>()
            .FirstOrDefaultAsync(candidate => candidate.Id == assetId, cancellationToken)
            .ConfigureAwait(false);

        if (asset is null)
        {
            return;
        }

        // Fills blanks only. A serial somebody typed is evidence; one a machine
        // reported is a claim, and letting the claim win means a mislabelled PC
        // rewrites the register.
        asset.SerialNumber ??= serialNumber;
        asset.Hostname = hostname;

        db.Add(new AssetEvent
        {
            AssetId = assetId,
            EventType = "AgentLinked",
            Description = $"Linked to the machine reporting as {hostname}",
            EventOnUtc = clock.UtcNow,
            PerformedBy = "discovery-review",
        });
    }

    public async Task<int> RegisterFromDiscoveryAsync(
        DiscoveredAssetRegistration registration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registration);

        bool numberTaken = await db.Set<Asset>()
            .AnyAsync(asset => asset.AssetNumber == registration.AssetNumber, cancellationToken)
            .ConfigureAwait(false);

        if (numberTaken)
        {
            throw new InvalidOperationException(
                $"Asset number {registration.AssetNumber} is already in use.");
        }

        AssetStatus inStock = await db.Set<AssetStatus>()
            .FirstAsync(status => status.StatusName == "In Stock", cancellationToken)
            .ConfigureAwait(false);

        Asset asset = new()
        {
            AssetNumber = registration.AssetNumber,
            AssetName = registration.Model ?? registration.Hostname,
            SerialNumber = registration.SerialNumber,
            Hostname = registration.Hostname,
            AssetCategoryId = registration.AssetCategoryId,
            // In Stock, never allocated. What the machine reports says nothing
            // about who owns it, and guessing would put a holder on the record
            // that nobody approved.
            AssetStatusId = inStock.Id,
            CurrentLocationId = registration.LocationId,
        };

        db.Add(asset);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        db.Add(new AssetHardwareDetail
        {
            AssetId = asset.Id,
            Make = registration.Manufacturer,
            Model = registration.Model,
        });

        db.Add(new AssetSoftwareDetail
        {
            AssetId = asset.Id,
            OperatingSystem = registration.OperatingSystem,
        });

        db.Add(new AssetEvent
        {
            AssetId = asset.Id,
            EventType = "Created",
            Description = $"Registered from discovery of {registration.Hostname}",
            EventOnUtc = clock.UtcNow,
            PerformedBy = "discovery-review",
        });

        return asset.Id;
    }
}
