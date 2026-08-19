namespace AMS.Modules.ServiceLevel.Features.SetBranchCalendar;

/// <summary>
/// The week as it now stands.
/// </summary>
/// <param name="BranchId">The branch.</param>
/// <param name="WorkingDayCount">How many weekdays are worked.</param>
/// <param name="WorkingSaturdayCount">How many Saturdays of the month, when Saturday is worked at all.</param>
public sealed record SetBranchCalendarResponse(
    int BranchId,
    int WorkingDayCount,
    int WorkingSaturdayCount);
