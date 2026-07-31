using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Verification.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Verification.Features.ManageCycles;

/// <summary>A verification campaign and how far it got.</summary>
public sealed record CycleRow(
    int Id,
    string CycleName,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool IsActive,
    DateTime? ClosedOnUtc,
    int VerifiedCount);

/// <summary>A campaign to open.</summary>
public sealed record CreateCycleRequest(string CycleName, DateOnly StartDate, DateOnly? EndDate);

/// <summary>Opening and closing verification campaigns.</summary>
internal static class CycleEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapCycles(this RouteGroupBuilder group)
    {
        group.MapGet("/cycles", ListAsync)
             .RequireCapability(Capabilities.VerificationView)
             .WithName("ListVerificationCycles")
             .WithSummary("Verification campaigns, newest first.");

        group.MapPost("/cycles", CreateAsync)
             .RequireCapability(Capabilities.VerificationCycleManage)
             .WithName("CreateVerificationCycle")
             .WithSummary("Open a verification campaign.");

        group.MapPost("/cycles/{cycleId:int}/close", CloseAsync)
             .RequireCapability(Capabilities.VerificationCycleManage)
             .WithName("CloseVerificationCycle")
             .WithSummary("Close a campaign and freeze its results.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<CycleRow>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<CycleRow> rows = await db.Set<PhysicalVerificationCycle>()
            .AsNoTracking()
            .OrderByDescending(cycle => cycle.StartDate)
            .Select(cycle => new CycleRow(
                cycle.Id,
                cycle.CycleName,
                cycle.StartDate,
                cycle.EndDate,
                cycle.IsActive,
                cycle.ClosedOnUtc,
                db.Set<PhysicalVerification>().Count(v => v.PhysicalVerificationCycleId == cycle.Id)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<CycleRow>>(rows);
    }

    /// <summary>
    /// Opens a campaign.
    /// </summary>
    /// <remarks>
    /// One active cycle at a time, guaranteed by a filtered unique index rather
    /// than a read-then-write check. Two people opening the annual cycle at once
    /// both pass such a check, and the result is captures split across two
    /// campaigns with neither one complete — which is discovered at the end,
    /// when it cannot be fixed.
    /// </remarks>
    private static async Task<Results<Created<CycleRow>, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateCycleRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.CycleName))
        {
            return TypedResults.Problem("A cycle needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.EndDate is { } end && end < request.StartDate)
        {
            return TypedResults.Problem(
                "A cycle cannot end before it starts.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        PhysicalVerificationCycle cycle = new()
        {
            CycleName = request.CycleName.Trim(),
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            IsActive = true,
        };

        db.Add(cycle);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                "A verification cycle is already open, or that name is taken. Close the current one first.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/verification/cycles/{cycle.Id}",
            new CycleRow(cycle.Id, cycle.CycleName, cycle.StartDate, cycle.EndDate, true, null, 0));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> CloseAsync(
        int cycleId,
        AmsDbContext db,
        IClock clock,
        CancellationToken cancellationToken)
    {
        PhysicalVerificationCycle? cycle = await db.Set<PhysicalVerificationCycle>()
            .FirstOrDefaultAsync(candidate => candidate.Id == cycleId, cancellationToken)
            .ConfigureAwait(false);

        if (cycle is null)
        {
            return TypedResults.Problem("Cycle not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (!cycle.IsActive)
        {
            return TypedResults.Problem(
                "That cycle is already closed.",
                statusCode: StatusCodes.Status409Conflict);
        }

        cycle.IsActive = false;
        cycle.ClosedOnUtc = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
