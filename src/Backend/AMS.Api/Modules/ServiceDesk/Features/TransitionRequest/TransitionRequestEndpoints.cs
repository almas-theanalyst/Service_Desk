using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Notifications.Contracts;
using AMS.Api.Modules.ServiceDesk.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.ServiceDesk.Features.TransitionRequest;

/// <summary>Who to give the ticket to.</summary>
public sealed record AssignRequestBody(int AssignedToUserId);

/// <summary>Notes accompanying a transition. Required for resolve and reject.</summary>
public sealed record TransitionBody(string? Notes);

/// <summary>
/// Moving a ticket through its workflow.
/// </summary>
/// <remarks>
/// Every transition writes a history row in the same transaction as the status
/// change. The status alone answers "where is this now"; the history answers
/// "who sat on it for three days", which is the question a service desk is
/// actually asked.
/// </remarks>
internal static class TransitionRequestEndpoints
{
    public static RouteGroupBuilder MapTransitions(this RouteGroupBuilder group)
    {
        group.MapPost("/{requestId:int}/assign", AssignAsync)
             .RequireCapability(Capabilities.RequestAssign)
             .WithName("AssignRequest")
             .WithSummary("Give a ticket to somebody.");

        group.MapPost("/{requestId:int}/start", (int requestId, TransitionBody body, AmsDbContext db,
                IUserContext caller, IClock clock, CancellationToken token) =>
                TransitionAsync(requestId, RequestTransition.Start, body, db, caller, clock, token))
             .RequireCapability(Capabilities.RequestAssign)
             .WithName("StartRequest")
             .WithSummary("Begin work on a ticket.");

        group.MapPost("/{requestId:int}/hold", (int requestId, TransitionBody body, AmsDbContext db,
                IUserContext caller, IClock clock, CancellationToken token) =>
                TransitionAsync(requestId, RequestTransition.Hold, body, db, caller, clock, token))
             .RequireCapability(Capabilities.RequestAssign)
             .WithName("HoldRequest")
             .WithSummary("Put a ticket on hold.");

        group.MapPost("/{requestId:int}/resolve", (int requestId, TransitionBody body, AmsDbContext db,
                IUserContext caller, IClock clock, CancellationToken token) =>
                TransitionAsync(requestId, RequestTransition.Resolve, body, db, caller, clock, token))
             .RequireCapability(Capabilities.RequestAssign)
             .WithName("ResolveRequest")
             .WithSummary("Record how a ticket was resolved.");

        group.MapPost("/{requestId:int}/close", (int requestId, TransitionBody body, AmsDbContext db,
                IUserContext caller, IClock clock, CancellationToken token) =>
                TransitionAsync(requestId, RequestTransition.Close, body, db, caller, clock, token))
             .RequireCapability(Capabilities.RequestAssign)
             .WithName("CloseRequest")
             .WithSummary("Close a resolved ticket.");

        group.MapPost("/{requestId:int}/reject", (int requestId, TransitionBody body, AmsDbContext db,
                IUserContext caller, IClock clock, CancellationToken token) =>
                TransitionAsync(requestId, RequestTransition.Reject, body, db, caller, clock, token))
             .RequireCapability(Capabilities.RequestAssign)
             .WithName("RejectRequest")
             .WithSummary("Reject a ticket that will not be worked.");

        group.MapPost("/{requestId:int}/reopen", (int requestId, TransitionBody body, AmsDbContext db,
                IUserContext caller, IClock clock, CancellationToken token) =>
                TransitionAsync(requestId, RequestTransition.Reopen, body, db, caller, clock, token))
             .RequireCapability(Capabilities.RequestCreate)
             .WithName("ReopenRequest")
             .WithSummary("Send a ticket back to the queue.");

        return group;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> AssignAsync(
        int requestId,
        [FromBody] AssignRequestBody body,
        AmsDbContext db,
        IUserContext caller,
        INotificationWriter notifications,
        IClock clock,
        CancellationToken cancellationToken)
    {
        ServiceRequest? request = await LoadAsync(db, requestId, cancellationToken).ConfigureAwait(false);

        if (request is null || !caller.CanReachBranch(request.LocationId))
        {
            return TypedResults.Problem("Request not found.", statusCode: StatusCodes.Status404NotFound);
        }

        string current = await StatusNameAsync(db, request.RequestStatusId, cancellationToken).ConfigureAwait(false);

        if (!RequestStatusMachine.CanTransition(current, RequestTransition.Assign))
        {
            return Refused(current, RequestTransition.Assign);
        }

        RequestStatus? assigned = await FindStatusAsync(db, RequestStatusMachine.Assigned, cancellationToken)
            .ConfigureAwait(false);

        if (assigned is null)
        {
            return TypedResults.Problem(
                "The 'Assigned' status is not configured.",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        await db.ExecuteInTransactionAsync(async token =>
        {
            request.AssignedToUserId = body.AssignedToUserId;
            request.AssignedOnUtc = clock.UtcNow;
            request.RequestStatusId = assigned.Id;

            db.Add(new RequestHistory
            {
                ServiceRequestId = requestId,
                EntryText = $"Assigned by {caller.DisplayName}",
                ToStatusId = assigned.Id,
                AssignedToUserId = body.AssignedToUserId,
                OccurredOnUtc = clock.UtcNow,
                PerformedBy = caller.DisplayName,
            });

            await notifications.WriteAsync(
                [new NotificationEntry(
                    body.AssignedToUserId,
                    $"{request.RequestNumber} has been assigned to you: {request.Subject}",
                    $"/service-desk/{requestId}")],
                token).ConfigureAwait(false);

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    /// <summary>Applies one transition, guarded by the state machine.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> TransitionAsync(
        int requestId,
        RequestTransition transition,
        TransitionBody body,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        // Resolving or rejecting without saying what happened leaves the next
        // person reading the ticket with a status and no story.
        if (transition is RequestTransition.Resolve or RequestTransition.Reject
            && string.IsNullOrWhiteSpace(body.Notes))
        {
            return TypedResults.Problem(
                transition == RequestTransition.Resolve
                    ? "Say how the request was resolved."
                    : "Say why the request is being rejected.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        ServiceRequest? request = await LoadAsync(db, requestId, cancellationToken).ConfigureAwait(false);

        if (request is null)
        {
            return TypedResults.Problem("Request not found.", statusCode: StatusCodes.Status404NotFound);
        }

        // The requester may reopen their own ticket wherever it sits; everything
        // else is branch-scoped to whoever works the queue.
        bool isRequester = request.RequestedByEmployeeId == caller.EmployeeId;

        if (!isRequester && !caller.CanReachBranch(request.LocationId))
        {
            return TypedResults.Problem("Request not found.", statusCode: StatusCodes.Status404NotFound);
        }

        string current = await StatusNameAsync(db, request.RequestStatusId, cancellationToken).ConfigureAwait(false);

        if (RequestStatusMachine.Target(current, transition) is not { } targetName)
        {
            return Refused(current, transition);
        }

        RequestStatus? target = await FindStatusAsync(db, targetName, cancellationToken).ConfigureAwait(false);

        if (target is null)
        {
            return TypedResults.Problem(
                $"The '{targetName}' status is not configured.",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        int fromStatusId = request.RequestStatusId;

        await db.ExecuteInTransactionAsync(async token =>
        {
            request.RequestStatusId = target.Id;

            if (transition == RequestTransition.Resolve)
            {
                request.Resolution = body.Notes;
                request.ResolvedOnUtc = clock.UtcNow;
            }

            if (transition == RequestTransition.Close)
            {
                request.ClosedOnUtc = clock.UtcNow;
            }

            if (transition == RequestTransition.Reopen)
            {
                // Cleared so the ageing clock and the closed-queue filters treat
                // it as open again rather than as a closed ticket that moved.
                request.ResolvedOnUtc = null;
                request.ClosedOnUtc = null;
            }

            db.Add(new RequestHistory
            {
                ServiceRequestId = requestId,
                EntryText = string.IsNullOrWhiteSpace(body.Notes)
                    ? $"{transition} by {caller.DisplayName}"
                    : $"{transition} by {caller.DisplayName}: {body.Notes}",
                FromStatusId = fromStatusId,
                ToStatusId = target.Id,
                OccurredOnUtc = clock.UtcNow,
                PerformedBy = caller.DisplayName,
            });

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static ProblemHttpResult Refused(string current, RequestTransition transition) =>
        TypedResults.Problem(
            $"A request that is {current} cannot be {transition.ToString().ToLowerInvariant()}ed. " +
            $"That is only possible from: {string.Join(", ", RequestStatusMachine.LegalSources(transition))}.",
            statusCode: StatusCodes.Status409Conflict);

    private static Task<ServiceRequest?> LoadAsync(AmsDbContext db, int requestId, CancellationToken cancellationToken) =>
        db.Set<ServiceRequest>().FirstOrDefaultAsync(request => request.Id == requestId, cancellationToken);

    private static async Task<string> StatusNameAsync(AmsDbContext db, int statusId, CancellationToken cancellationToken) =>
        await db.Set<RequestStatus>()
            .AsNoTracking()
            .Where(status => status.Id == statusId)
            .Select(status => status.StatusName)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);

    private static Task<RequestStatus?> FindStatusAsync(AmsDbContext db, string name, CancellationToken cancellationToken) =>
        db.Set<RequestStatus>().FirstOrDefaultAsync(status => status.StatusName == name, cancellationToken);
}
