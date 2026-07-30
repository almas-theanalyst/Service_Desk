namespace AMS.Api.Common.Time;

/// <summary>
/// The only sanctioned source of "now". <c>DateTime.UtcNow</c> is banned
/// (BannedSymbols.txt) so ageing bands, contract expiry windows and PV cycle
/// deadlines can be tested without waiting for a real date to arrive.
/// </summary>
/// <remarks>
/// Everything stored is UTC — Schema v2 defaults every <c>datetime2</c> to
/// <c>SYSUTCDATETIME()</c>. <see cref="Today"/> exists because "expires in 13
/// days" is a question about the local calendar day, not about an instant, and
/// answering it from a UTC timestamp is off by one for half of every day.
/// </remarks>
public interface IClock
{
    /// <summary>Current instant, UTC. What gets written to every <c>*OnUtc</c> column.</summary>
    DateTime UtcNow { get; }

    /// <summary>The current date in the organisation's local time zone.</summary>
    DateOnly Today { get; }
}
