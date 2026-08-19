namespace AMS.Modules.ServiceLevel.Domain;

/// <summary>
/// Mirrors <c>[ServiceLevel].[HolidayBranch]</c> in AMS_Consolidated_Design_v2.sql.
/// </summary>
public sealed class HolidayBranch
{
    public int HolidayCalendarId { get; set; }

    public int BranchId { get; set; }

    public DateTime CreatedOnUtc { get; set; }

    public string? CreatedBy { get; set; }
}
