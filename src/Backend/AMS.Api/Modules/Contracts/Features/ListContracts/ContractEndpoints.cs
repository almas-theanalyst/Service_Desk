using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Contracts.Domain;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Contracts.Features.ListContracts;

/// <summary>
/// One row of the contract register. <c>DaysToExpiry</c> is negative once the
/// contract has lapsed, which is deliberately visible rather than clamped —
/// "expired 40 days ago" is the row somebody needs to act on.
/// </summary>
public sealed record ContractListItem(
    int Id,
    string ContractNumber,
    string ContractName,
    string ContractType,
    string? VendorName,
    DateOnly StartDate,
    DateOnly EndDate,
    int DaysToExpiry,
    decimal? ContractValue,
    int CoveredAssetCount,
    bool AutoRenew,
    int RenewalCount);

/// <summary>A new contract.</summary>
public sealed record CreateContractRequest(
    string ContractNumber,
    string ContractName,
    ContractType ContractType,
    int? VendorId,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal? ContractValue,
    bool AutoRenew);

/// <summary>The contract register and renewal.</summary>
internal static class ContractEndpoints
{
    public static RouteGroupBuilder MapContracts(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync)
             .RequireCapability(Capabilities.ContractManage)
             .WithName("ListContracts")
             .WithSummary("Contracts with days to expiry.");

        group.MapPost("/", CreateAsync)
             .RequireCapability(Capabilities.ContractManage)
             .WithName("CreateContract")
             .WithSummary("Add a contract.");

        group.MapPost("/{contractId:int}/renew", RenewAsync)
             .RequireCapability(Capabilities.ContractManage)
             .WithName("RenewContract")
             .WithSummary("Extend a contract to a new end date.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<ContractListItem>>> ListAsync(
        AmsDbContext db,
        IVendorLookup vendors,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var rows = await db.Set<Contract>()
            .AsNoTracking()
            .OrderBy(contract => contract.EndDate)
            .Select(contract => new
            {
                contract.Id,
                contract.ContractNumber,
                contract.ContractName,
                contract.ContractType,
                contract.VendorId,
                contract.StartDate,
                contract.EndDate,
                contract.ContractValue,
                contract.AutoRenew,
                contract.RenewalCount,
                CoveredAssetCount = db.Set<ContractAsset>().Count(link => link.ContractId == contract.Id),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> vendorNames = await vendors
            .GetNamesAsync([.. rows.Select(row => row.VendorId).OfType<int>()], cancellationToken)
            .ConfigureAwait(false);

        // Days to expiry is a calendar-day question, so it comes from the
        // organisation's local today rather than from a UTC timestamp — off by
        // one for half of every day otherwise.
        DateOnly today = clock.Today;

        ContractListItem[] items =
        [
            .. rows.Select(row => new ContractListItem(
                row.Id,
                row.ContractNumber,
                row.ContractName,
                row.ContractType.ToString(),
                row.VendorId is { } vendorId ? vendorNames.GetValueOrDefault(vendorId) : null,
                row.StartDate,
                row.EndDate,
                row.EndDate.DayNumber - today.DayNumber,
                row.ContractValue,
                row.CoveredAssetCount,
                row.AutoRenew,
                row.RenewalCount))
        ];

        return TypedResults.Ok<IReadOnlyCollection<ContractListItem>>(items);
    }

    private static async Task<Results<Created, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateContractRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (request.EndDate < request.StartDate)
        {
            return TypedResults.Problem(
                "The end date cannot be before the start date.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        bool duplicate = await db.Set<Contract>()
            .AnyAsync(contract => contract.ContractNumber == request.ContractNumber, cancellationToken)
            .ConfigureAwait(false);

        if (duplicate)
        {
            return TypedResults.Problem(
                $"Contract {request.ContractNumber} already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        db.Add(new Contract
        {
            ContractNumber = request.ContractNumber,
            ContractName = request.ContractName,
            ContractType = request.ContractType,
            VendorId = request.VendorId,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            ContractValue = request.ContractValue,
            AutoRenew = request.AutoRenew,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Created("/api/contracts");
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RenewAsync(
        int contractId,
        [FromBody] DateOnly newEndDate,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        Contract? contract = await db.Set<Contract>()
            .FirstOrDefaultAsync(candidate => candidate.Id == contractId, cancellationToken)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return TypedResults.Problem("Contract not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (newEndDate <= contract.EndDate)
        {
            return TypedResults.Problem(
                "A renewal has to extend the contract past its current end date.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        contract.EndDate = newEndDate;
        contract.RenewalCount++;

        // The reminder log is cleared so the new window's thresholds fire again.
        // Without this, a renewed contract silently never warns anyone a second
        // time, and the failure only shows up the day it lapses.
        await db.Set<ContractReminderLog>()
            .Where(log => log.ContractId == contractId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
