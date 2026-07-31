using System.ComponentModel.DataAnnotations;

namespace AMS.DiscoveryAgent;

/// <summary>
/// Everything the agent needs to know, bound from the <c>Agent</c> section and
/// validated at startup.
/// </summary>
/// <remarks>
/// Validated on start rather than on first use: an agent rolled out to two
/// hundred machines with a typo in the server address should fail visibly on
/// the first one, not sit in a retry loop looking healthy while collecting
/// nothing anybody receives.
/// </remarks>
public sealed class AgentOptions
{
    public const string SectionName = "Agent";

    /// <summary>Base address of AMS.Api, e.g. <c>https://ams.example.com</c>.</summary>
    [Required]
    [Url]
    public string ApiBaseUrl { get; set; } = "http://localhost:1600";

    /// <summary>
    /// The rollout batch's key, sent as <c>X-Api-Key</c>.
    /// </summary>
    /// <remarks>
    /// Per batch rather than per machine: a key is revoked when a rollout is
    /// retired or leaks, and revoking two hundred individual keys is a thing
    /// nobody does in time.
    /// </remarks>
    [Required]
    [MinLength(16)]
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// How often to send a full inventory snapshot.
    /// </summary>
    /// <remarks>
    /// Daily. Hardware changes when somebody opens the case, which is not an
    /// hourly event, and a full snapshot with its software list is two orders of
    /// magnitude larger than a heartbeat.
    /// </remarks>
    [Range(typeof(TimeSpan), "00:05:00", "7.00:00:00")]
    public TimeSpan InventoryInterval { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// How often to report live health.
    /// </summary>
    /// <remarks>
    /// Five minutes. The stale-agent report treats seven days of silence as
    /// "possibly missing", so this only has to be frequent enough that a machine
    /// which is genuinely on never looks silent.
    /// </remarks>
    [Range(typeof(TimeSpan), "00:01:00", "01:00:00")]
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Per-request ceiling. Short: a hung post must not delay the next reading.</summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:05:00")]
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Where unsent inventory snapshots wait for a connection.
    /// </summary>
    /// <remarks>
    /// Under ProgramData rather than the install directory, so an upgrade that
    /// replaces the binaries does not discard a queue collected over a weekend.
    /// </remarks>
    [Required]
    public string QueueDirectory { get; set; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "AMS",
            "DiscoveryAgent",
            "queue");

    /// <summary>
    /// Most snapshots to keep on disk.
    /// </summary>
    /// <remarks>
    /// A laptop off the network for a month would otherwise accumulate thirty
    /// snapshots of a machine that has not changed. The newest is the one worth
    /// having, so the oldest are dropped first.
    /// </remarks>
    [Range(1, 1000)]
    public int MaxQueuedSnapshots { get; set; } = 14;
}
