namespace AMS.Modules.ServiceLevel.Domain;

/// <summary>
/// Mirrors <c>[ServiceLevel].[BranchSaturdayRule]</c> in AMS_Consolidated_Design_v2.sql.
/// </summary>
public sealed class BranchSaturdayRule
{
    public int Id { get; set; }

    public int BranchOperationalHourId { get; set; }

    public byte Occurrence { get; set; }

    public bool IsWorking { get; set; }
}
