using AMS.SharedKernel.Messaging;

namespace AMS.Modules.ServiceLevel.Features.GetBranchCalendar;

/// <summary>
/// One branch's working week. Catalogue: Operational Hours Setup.
/// </summary>
public sealed record GetBranchCalendarQuery(
    int BranchId) : IQuery<GetBranchCalendarResponse>;
