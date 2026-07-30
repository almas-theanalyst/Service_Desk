namespace AssetDiscoveryAgent.Time;

/// <summary>
/// The agent's only source of the current instant.
/// </summary>
/// <remarks>
/// Mirrors <c>AMS.Api.Common.Time.IClock</c> deliberately rather than sharing it: the
/// agent ships as a standalone executable onto workstations and must not drag the API
/// assembly along. Only <see cref="UtcNow"/> is exposed — the agent has no branch and
/// therefore no meaningful "today"; every timestamp it produces is a UTC instant that
/// the server interprets against the device's branch.
/// <para>
/// The indirection is not ceremony. Inventory cadence ("has a day passed since the
/// last full scan?") is the agent's only real piece of scheduling logic, and with an
/// injected clock it can be tested in milliseconds instead of by waiting a day.
/// </para>
/// </remarks>
public interface IClock
{
    /// <summary>The current UTC instant.</summary>
    DateTime UtcNow { get; }
}
