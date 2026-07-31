using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Organization.Contracts;
using AMS.Api.Modules.ServiceDesk.Data;
using AMS.Api.Modules.ServiceDesk.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.ServiceDesk.Features.ListRequests;

/// <summary>One row of the service desk queue.</summary>
public sealed record RequestListItem(
    int Id,
    string RequestNumber,
    string Kind,
    string Subject,
    string Priority,
    string RequesterName,
    string? AssigneeName,
    string Status,
    bool IsClosed,
    DateTime CreatedOnUtc,
    double AgeInHours);

/// <summary>One entry of a ticket's history.</summary>
public sealed record RequestHistoryEntry(DateTime OccurredOnUtc, string EntryText, string PerformedBy);

/// <summary>A new ticket.</summary>
public sealed record CreateRequestRequest(
    RequestKind Kind,
    string Subject,
    string? Description,
    RequestPriority Priority,
    int? AssetId,
    int? OnBehalfOfEmployeeId,
    int? RequestCategoryId,
    int? RequestSubCategoryId);

/// <summary>The queue, a ticket's history, and raising one.</summary>
internal static class ServiceRequestEndpoints
{
    public static RouteGroupBuilder MapServiceRequests(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync)
             .RequireCapability(Capabilities.RequestView)
             .WithName("ListRequests")
             .WithSummary("Service requests visible to the caller.");

        group.MapGet("/{requestId:int}/history", HistoryAsync)
             .RequireCapability(Capabilities.RequestView)
             .WithName("GetRequestHistory")
             .WithSummary("Every status change and reassignment on one request.");

        group.MapPost("/", CreateAsync)
             .RequireCapability(Capabilities.RequestCreate)
             .WithName("CreateRequest")
             .WithSummary("Raise a ticket, asset issue or new-service request.");

        return group;
    }

    /// <summary>
    /// The queue.
    /// </summary>
    /// <remarks>
    /// A caller without the assign capability sees only their own requests, and
    /// that narrowing happens here from the token — not in the client. A client
    /// filter is a display choice; this is the boundary.
    /// </remarks>
    private static async Task<Ok<IReadOnlyCollection<RequestListItem>>> ListAsync(
        AmsDbContext db,
        IUserContext caller,
        IEmployeeLookup employees,
        IClock clock,
        CancellationToken cancellationToken,
        [FromQuery] bool openOnly = false)
    {
        IQueryable<ServiceRequest> query = db.Set<ServiceRequest>().AsNoTracking();

        if (caller.Has(Capabilities.RequestAssign))
        {
            query = query.InCallerBranches(caller, request => request.LocationId);
        }
        else
        {
            query = query.Where(request => request.RequestedByEmployeeId == caller.EmployeeId
                                        || request.OnBehalfOfEmployeeId == caller.EmployeeId);
        }

        if (openOnly)
        {
            query = query.Where(request => !request.RequestStatus!.IsClosedState);
        }

        var rows = await query
            .OrderByDescending(request => request.CreatedOnUtc)
            .Take(500)
            .Select(request => new
            {
                request.Id,
                request.RequestNumber,
                request.RequestKind,
                request.Subject,
                request.Priority,
                request.RequestedByEmployeeId,
                request.AssignedToUserId,
                StatusName = request.RequestStatus!.StatusName,
                request.RequestStatus!.IsClosedState,
                request.CreatedOnUtc,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> names = await employees
            .GetNamesAsync([.. rows.Select(row => row.RequestedByEmployeeId)], cancellationToken)
            .ConfigureAwait(false);

        DateTime now = clock.UtcNow;

        RequestListItem[] items =
        [
            .. rows.Select(row => new RequestListItem(
                row.Id,
                row.RequestNumber,
                row.RequestKind.ToString(),
                row.Subject,
                row.Priority.ToString(),
                names.GetValueOrDefault(row.RequestedByEmployeeId) ?? "—",
                row.AssignedToUserId is null ? null : $"User {row.AssignedToUserId}",
                row.StatusName,
                row.IsClosedState,
                row.CreatedOnUtc,
                Math.Round((now - row.CreatedOnUtc).TotalHours, 1)))
        ];

        return TypedResults.Ok<IReadOnlyCollection<RequestListItem>>(items);
    }

    private static async Task<Ok<IReadOnlyCollection<RequestHistoryEntry>>> HistoryAsync(
        int requestId,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<RequestHistoryEntry> entries = await db.Set<RequestHistory>()
            .AsNoTracking()
            .Where(entry => entry.ServiceRequestId == requestId)
            .OrderBy(entry => entry.OccurredOnUtc)
            .Select(entry => new RequestHistoryEntry(entry.OccurredOnUtc, entry.EntryText, entry.PerformedBy))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<RequestHistoryEntry>>(entries);
    }

    private static async Task<Results<Created<string>, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateRequestRequest request,
        AmsDbContext db,
        IUserContext caller,
        RequestNumberGenerator numbers,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Subject))
        {
            return TypedResults.Problem("A subject is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        // A subcategory that belongs to a different category would classify the
        // ticket as two unrelated things at once, and every report grouping on
        // either column would then disagree with the other.
        if (request.RequestSubCategoryId is { } subCategoryId)
        {
            bool belongs = await db.Set<RequestSubCategory>()
                .AnyAsync(
                    sub => sub.Id == subCategoryId
                        && sub.IsActive
                        && sub.RequestCategoryId == request.RequestCategoryId,
                    cancellationToken)
                .ConfigureAwait(false);

            if (!belongs)
            {
                return TypedResults.Problem(
                    "That subcategory does not belong to the chosen category.",
                    statusCode: StatusCodes.Status400BadRequest);
            }
        }

        if (request.RequestCategoryId is { } categoryId
            && !await db.Set<RequestCategory>()
                .AnyAsync(category => category.Id == categoryId && category.IsActive, cancellationToken)
                .ConfigureAwait(false))
        {
            return TypedResults.Problem(
                "That category is not one tickets can be raised under.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        RequestStatus? openStatus = await db.Set<RequestStatus>()
            .FirstOrDefaultAsync(status => !status.IsClosedState, cancellationToken)
            .ConfigureAwait(false);

        if (openStatus is null)
        {
            return TypedResults.Problem(
                "No open request status is configured.",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        string number = await numbers.NextAsync(request.Kind, cancellationToken).ConfigureAwait(false);

        ServiceRequest serviceRequest = new()
        {
            RequestNumber = number,
            RequestKind = request.Kind,
            Subject = request.Subject,
            Description = request.Description,
            Priority = request.Priority,
            RequestStatusId = openStatus.Id,
            AssetId = request.AssetId,
            RequestCategoryId = request.RequestCategoryId,
            RequestSubCategoryId = request.RequestSubCategoryId,
            RequestedByEmployeeId = caller.EmployeeId ?? 0,
            OnBehalfOfEmployeeId = request.OnBehalfOfEmployeeId,
            LocationId = caller.BranchIds.FirstOrDefault(),
        };

        db.Add(serviceRequest);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The first history entry is written with the request, not after it, so
        // a ticket can never exist with an empty trail.
        db.Add(new RequestHistory
        {
            ServiceRequestId = serviceRequest.Id,
            EntryText = $"Created by {caller.DisplayName}",
            ToStatusId = openStatus.Id,
            OccurredOnUtc = clock.UtcNow,
            PerformedBy = caller.DisplayName,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Created($"/api/requests/{serviceRequest.Id}", number);
    }
}
