using AMS.SharedKernel.Messaging;

namespace AMS.Modules.ServiceLevel.Features.SetHolidayBranches;

/// <summary>
/// Say which branches observe a regional holiday. Catalogue: Holiday Calendar.
/// </summary>
public sealed record SetHolidayBranchesCommand(
    int Id,
    IReadOnlyList<int> BranchIds) : ICommand<SetHolidayBranchesResponse>;
