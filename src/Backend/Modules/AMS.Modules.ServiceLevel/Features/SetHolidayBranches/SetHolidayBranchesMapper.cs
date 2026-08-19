namespace AMS.Modules.ServiceLevel.Features.SetHolidayBranches;

/// <summary>
/// Request to command. Explicit,
/// greppable, compile-checked - no AutoMapper (docs/02 §4).
/// </summary>
public static class SetHolidayBranchesMapper
{
    public static SetHolidayBranchesCommand ToCommand(SetHolidayBranchesRequest request, int id)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new SetHolidayBranchesCommand(
            id,
            request.BranchIds);
    }
}
