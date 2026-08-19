using AMS.Modules.ServiceLevel.Domain;
using AMS.Modules.ServiceLevel.Persistence;
using AMS.SharedKernel.Abstractions;
using AMS.SharedKernel.Messaging;
using AMS.SharedKernel.Persistence;
using AMS.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace AMS.Modules.ServiceLevel.Features.SetHolidayBranches;

/// <summary>
/// Say which branches observe a regional holiday. Catalogue: Holiday Calendar.
/// </summary>
/// <remarks>
/// The whole set at once, for the reason a support team's membership is: add
/// and remove endpoints would make the screen compute a difference against a
/// list that may have moved under it.
/// </remarks>
public sealed class SetHolidayBranchesHandler(
    ServiceLevelDbContext db,
    IClock clock,
    ICurrentUser currentUser,
    SqlErrorTranslator sqlErrors)
    : IRequestHandler<SetHolidayBranchesCommand, SetHolidayBranchesResponse>
{
    public async Task<Result<SetHolidayBranchesResponse>> HandleAsync(
        SetHolidayBranchesCommand request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var holiday = await db.HolidayCalendars.SingleOrDefaultAsync(h => h.Id == request.Id, ct);
        if (holiday is null)
        {
            return Error.NotFound("Holiday", request.Id);
        }

        var wanted = request.BranchIds.Distinct().ToList();

        if (!holiday.AppliesToAllBranches && wanted.Count == 0)
        {
            return Error.Validation(
                "Holiday.NoBranches",
                "A holiday that does not apply to all branches must name at least one.");
        }

        var existing = await db.HolidayBranches
            .Where(l => l.HolidayCalendarId == holiday.Id)
            .ToListAsync(ct);

        // Kept rather than replaced wholesale, so CreatedOnUtc still says when
        // a branch actually started observing it.
        db.HolidayBranches.RemoveRange(
            existing.Where(l => !wanted.Contains(l.BranchId)));

        var now = clock.UtcNow;

        foreach (var locationId in wanted.Where(id => existing.TrueForAll(l => l.BranchId != id)))
        {
            db.HolidayBranches.Add(new HolidayBranch
            {
                HolidayCalendarId = holiday.Id,
                BranchId = locationId,
                CreatedOnUtc = now,
                CreatedBy = currentUser.Username,
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException sql)
        {
            var error = sqlErrors.Translate(sql.Number, sql.Message);
            if (error is not null)
            {
                return error;
            }

            throw;
        }

        return new SetHolidayBranchesResponse(holiday.Id, wanted.Count);
    }
}
