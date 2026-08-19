namespace AMS.Modules.ServiceLevel.Features.SetHolidayBranches;

/// <summary>
/// How many branches observe it now.
/// </summary>
/// <param name="Id">The holiday.</param>
/// <param name="BranchCount">The branches attached to it.</param>
public sealed record SetHolidayBranchesResponse(
    int Id,
    int BranchCount);
