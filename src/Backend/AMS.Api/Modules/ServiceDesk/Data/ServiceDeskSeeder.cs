using AMS.Api.Common.Abstractions;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.ServiceDesk.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.ServiceDesk.Data;

/// <summary>
/// The ticket status machine and the request categories.
/// </summary>
/// <remarks>
/// Reference data in every environment. Raising a ticket resolves the first
/// non-closed status, so with none configured the endpoint returns a 500 on the
/// very first request anyone makes.
/// </remarks>
internal sealed class ServiceDeskSeeder : IModuleSeeder
{
    public int Order => 40;

    public async Task SeedAsync(AmsDbContext db, bool includeSampleData, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        HashSet<string> existingStatuses = [.. await db.Set<RequestStatus>()
            .Select(status => status.StatusName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        (string Name, bool Closed, int Order)[] statuses =
        [
            ("Open", false, 1), ("Assigned", false, 2), ("InProgress", false, 3),
            ("OnHold", false, 4), ("Resolved", false, 5),
            ("Closed", true, 6), ("Rejected", true, 7),
        ];

        foreach ((string name, bool closed, int order) in statuses.Where(row => !existingStatuses.Contains(row.Name)))
        {
            db.Add(new RequestStatus { StatusName = name, IsClosedState = closed, DisplayOrder = order });
        }

        HashSet<string> existingCategories = [.. await db.Set<RequestCategory>()
            .Select(category => category.CategoryName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        string[] categories = ["Hardware", "Software", "Network", "Access Request", "New Joiner"];

        foreach (string category in categories.Where(name => !existingCategories.Contains(name)))
        {
            db.Add(new RequestCategory { CategoryName = category });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
