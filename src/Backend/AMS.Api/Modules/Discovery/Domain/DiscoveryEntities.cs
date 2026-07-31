using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Discovery.Domain;

/// <summary>What an administrator decided about a machine the agent could not match.</summary>
public enum DiscoveredDeviceStatus
{
    Pending = 0,
    Linked = 1,
    Registered = 2,
    Ignored = 3,
}

/// <summary>
/// The latest health reading for one asset. Overwritten, not appended.
/// </summary>
/// <remarks>
/// One row per asset by design — this answers "how is that machine right now",
/// and a table that grows by one row every five minutes per device answers it
/// slowly and expensively. The trend lives in
/// <see cref="AssetHealthHistory"/>.
/// </remarks>
public sealed class AssetHealth
{
    public int AssetId { get; set; }

    public string Hostname { get; set; } = string.Empty;

    /// <summary>Decimal, not double — these are compared against alert thresholds.</summary>
    public decimal CpuPercent { get; set; }

    public decimal MemoryPercent { get; set; }

    public decimal SystemDrivePercent { get; set; }

    public decimal? BatteryHealthPercent { get; set; }

    public int UptimeHours { get; set; }

    public string? LoggedInUser { get; set; }

    /// <summary>
    /// When the agent last spoke. The single most useful column here — an asset
    /// whose agent has gone quiet for a week is the first candidate for the
    /// missing-asset report.
    /// </summary>
    public DateTime LastSeenOnUtc { get; set; }
}

/// <summary>A retained sample, for trends. Purged beyond 90 days by the worker.</summary>
public sealed class AssetHealthHistory
{
    public long Id { get; set; }

    public int AssetId { get; set; }

    public decimal CpuPercent { get; set; }

    public decimal MemoryPercent { get; set; }

    public decimal SystemDrivePercent { get; set; }

    public DateTime CapturedOnUtc { get; set; }
}

/// <summary>One application found installed on one asset.</summary>
/// <remarks>
/// Absent software is marked <see cref="IsRemoved"/> rather than deleted, so
/// "when did that licence disappear from this machine" stays answerable.
/// </remarks>
public sealed class AssetInstalledSoftware
{
    public long Id { get; set; }

    public int AssetId { get; set; }

    public string SoftwareName { get; set; } = string.Empty;

    public string? Version { get; set; }

    public string? Publisher { get; set; }

    public DateTime FirstSeenOnUtc { get; set; }

    public DateTime LastSeenOnUtc { get; set; }

    public bool IsRemoved { get; set; }
}

/// <summary>
/// Software the organisation tracks: what is licensed, and what is not allowed.
/// </summary>
public sealed class SoftwareCatalog
{
    public int Id { get; set; }

    public string SoftwareName { get; set; } = string.Empty;

    public string? Publisher { get; set; }

    /// <summary>Seats owned. Compared against installs for the compliance report.</summary>
    public int? LicensedSeats { get; set; }

    /// <summary>Contract that owns the licence, when there is one.</summary>
    public int? ContractId { get; set; }

    public bool IsBlacklisted { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// A machine the agent reported that matched no asset.
/// </summary>
/// <remarks>
/// Queued for a human rather than registered automatically. Creating assets from
/// network discovery produces a registry full of plausible duplicates — the same
/// laptop under two hostnames, a VM counted as hardware — and a registry nobody
/// trusts is the same as no registry. The raw payload is kept so the reviewer
/// can see what the agent actually saw.
/// </remarks>
public sealed class DiscoveredDevice : IAuditable
{
    public int Id { get; set; }

    public string Hostname { get; set; } = string.Empty;

    public string? SerialNumber { get; set; }

    public string? Manufacturer { get; set; }

    public string? Model { get; set; }

    public string? OperatingSystem { get; set; }

    public string? MacAddress { get; set; }

    /// <summary>The agent's full payload, verbatim, for review.</summary>
    public string? RawPayloadJson { get; set; }

    public DiscoveredDeviceStatus Status { get; set; }

    /// <summary>Set when a reviewer linked this machine to an existing asset.</summary>
    public int? LinkedAssetId { get; set; }

    public DateTime FirstSeenOnUtc { get; set; }

    public DateTime LastSeenOnUtc { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>
/// A key issued to a rollout batch of agents.
/// </summary>
/// <remarks>
/// Only the hash is stored, exactly like a password — a key readable in the
/// database is a key anyone with a backup can post inventory with. The prefix is
/// kept in clear so a key can be identified and revoked without knowing it.
/// </remarks>
public sealed class AgentApiKey : IAuditable
{
    public int Id { get; set; }

    public string KeyName { get; set; } = string.Empty;

    /// <summary>First few characters, for identification in the UI. Not enough to authenticate with.</summary>
    public string KeyPrefix { get; set; } = string.Empty;

    public string KeyHash { get; set; } = string.Empty;

    public DateTime? LastUsedOnUtc { get; set; }

    public DateTime? RevokedOnUtc { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}
