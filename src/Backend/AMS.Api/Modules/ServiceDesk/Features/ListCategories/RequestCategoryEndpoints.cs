using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.ServiceDesk.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.ServiceDesk.Features.ListCategories;

/// <summary>One way of classifying a ticket, with the finer choices under it.</summary>
public sealed record RequestCategoryRow(
    int Id,
    string CategoryName,
    IReadOnlyCollection<RequestSubCategoryRow> SubCategories);

/// <summary>A subdivision of a category.</summary>
public sealed record RequestSubCategoryRow(int Id, string SubCategoryName);

/// <summary>
/// The classification list behind the ticket form.
/// </summary>
/// <remarks>
/// A lookup with no write endpoints: the categories are seeded and changing them
/// re-slices every report ever run off them, so that is a deployment rather than
/// something a user does between two tickets.
/// <para>
/// Inactive rows are omitted. A category somebody retired must stay readable on
/// the tickets that already carry it, which is why it is deactivated rather than
/// deleted, but offering it on a new ticket would undo the retirement.
/// </para>
/// </remarks>
internal static class RequestCategoryEndpoints
{
    public static RouteGroupBuilder MapRequestCategories(this RouteGroupBuilder group)
    {
        group.MapGet("/categories", ListAsync)
             .RequireCapability(Capabilities.RequestView)
             .WithName("ListRequestCategories")
             .WithSummary("Active ticket categories with their subcategories.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<RequestCategoryRow>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        // One round trip with the children projected inline. The form needs the
        // whole tree to populate a dependent dropdown, and fetching
        // subcategories per selection makes the second dropdown lag the first.
        List<RequestCategoryRow> rows = await db.Set<RequestCategory>()
            .AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.CategoryName)
            .Select(category => new RequestCategoryRow(
                category.Id,
                category.CategoryName,
                db.Set<RequestSubCategory>()
                  .Where(sub => sub.RequestCategoryId == category.Id && sub.IsActive)
                  .OrderBy(sub => sub.SubCategoryName)
                  .Select(sub => new RequestSubCategoryRow(sub.Id, sub.SubCategoryName))
                  .ToList()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<RequestCategoryRow>>(rows);
    }
}
