namespace AMS.Modules.ServiceLevel.Features.GetBranchCalendar;

/// <summary>
/// Request to query. Explicit,
/// greppable, compile-checked - no AutoMapper (docs/02 §4).
/// </summary>
public static class GetBranchCalendarMapper
{
    public static GetBranchCalendarQuery ToQuery(GetBranchCalendarRequest request, int locationId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new GetBranchCalendarQuery(
            locationId);
    }
}
