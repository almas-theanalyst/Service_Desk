namespace AMS.Modules.ServiceLevel.Domain;

/// <summary>
/// Mirrors <c>[ServiceLevel].[SlaPolicy]</c> in AMS_Consolidated_Design_v2.sql.
/// </summary>
/// <remarks>
/// System-versioned. Prior versions live in <c>[ServiceLevel].[SlaPolicyHistory]</c>,
/// readable with <c>TemporalAsOf</c>. The concurrency token is
/// <c>ConcurrencyStamp</c>, NOT the period columns (R2-22).
/// </remarks>
public sealed class SlaPolicy
{
    public int Id { get; set; }

    public required string PolicyName { get; set; }

    public string? Description { get; set; }

    public required string Priority { get; set; }

    public int ResponseTargetMinutes { get; set; }

    public int ResolutionTargetMinutes { get; set; }

    public bool RespectOperationalHours { get; set; }

    public bool RespectHolidays { get; set; }

    public bool RespectWeekends { get; set; }

    public int NearDueWarningMinutes { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedOnUtc { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }

    public string? ModifiedBy { get; set; }

    public Guid ConcurrencyStamp { get; set; }
}
