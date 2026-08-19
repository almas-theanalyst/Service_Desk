namespace AMS.Modules.ServiceLevel.Features.SetHolidayBranches;

/// <summary>
/// The HTTP wire shape. Never a domain entity in either direction (docs/01 §3).
/// </summary>
public sealed record SetHolidayBranchesRequest(
    IReadOnlyList<int> BranchIds);
