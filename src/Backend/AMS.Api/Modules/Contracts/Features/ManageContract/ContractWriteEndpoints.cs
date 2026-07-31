using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Contracts.Domain;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Contracts.Features.ManageContract;

/// <summary>One contract in full, with what it covers.</summary>
public sealed record ContractDetail(
    int Id,
    string ContractNumber,
    string ContractName,
    string ContractType,
    string? VendorName,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal? ContractValue,
    int? LicensedSeats,
    bool AutoRenew,
    int RenewalCount,
    string? Remarks,
    IReadOnlyCollection<CoveredAsset> CoveredAssets,
    byte[]? RowVersion);

/// <summary>An asset a contract covers.</summary>
public sealed record CoveredAsset(int AssetId, string AssetNumber, string AssetName);

/// <summary>Edits to a contract.</summary>
public sealed record UpdateContractRequest(
    string ContractName,
    int? VendorId,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal? ContractValue,
    int? LicensedSeats,
    bool AutoRenew,
    string? Remarks,
    byte[]? RowVersion);

/// <summary>Assets to bring under a contract.</summary>
public sealed record LinkAssetsRequest(IReadOnlyCollection<int> AssetIds);

/// <summary>Reading, editing and retiring contracts, and linking assets to them.</summary>
internal static class ContractWriteEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapContractWrites(this RouteGroupBuilder group)
    {
        group.MapGet("/{contractId:int}", GetAsync)
             .RequireCapability(Capabilities.ContractManage)
             .WithName("GetContract")
             .WithSummary("One contract and the assets it covers.");

        group.MapPut("/{contractId:int}", UpdateAsync)
             .RequireCapability(Capabilities.ContractManage)
             .WithName("UpdateContract")
             .WithSummary("Edit a contract.");

        group.MapDelete("/{contractId:int}", DeleteAsync)
             .RequireCapability(Capabilities.ContractManage)
             .WithName("DeleteContract")
             .WithSummary("Retire a contract. Soft delete — history keeps it.");

        group.MapPost("/{contractId:int}/assets", LinkAsync)
             .RequireCapability(Capabilities.ContractManage)
             .WithName("LinkContractAssets")
             .WithSummary("Bring assets under a contract.");

        group.MapDelete("/{contractId:int}/assets/{assetId:int}", UnlinkAsync)
             .RequireCapability(Capabilities.ContractManage)
             .WithName("UnlinkContractAsset")
             .WithSummary("Remove an asset from a contract.");

        return group;
    }

    private static async Task<Results<Ok<ContractDetail>, ProblemHttpResult>> GetAsync(
        int contractId,
        AmsDbContext db,
        IVendorLookup vendors,
        IAssetDescriptorReads assets,
        CancellationToken cancellationToken)
    {
        Contract? contract = await db.Set<Contract>()
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == contractId, cancellationToken)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return TypedResults.Problem("Contract not found.", statusCode: StatusCodes.Status404NotFound);
        }

        List<int> assetIds = await db.Set<ContractAsset>()
            .AsNoTracking()
            .Where(link => link.ContractId == contractId)
            .Select(link => link.AssetId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync(assetIds, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> vendorNames = await vendors
            .GetNamesAsync(contract.VendorId is { } vendorId ? [vendorId] : [], cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(new ContractDetail(
            contract.Id,
            contract.ContractNumber,
            contract.ContractName,
            contract.ContractType.ToString(),
            contract.VendorId is { } id ? vendorNames.GetValueOrDefault(id) : null,
            contract.StartDate,
            contract.EndDate,
            contract.ContractValue,
            contract.LicensedSeats,
            contract.AutoRenew,
            contract.RenewalCount,
            contract.Remarks,
            [
                .. assetIds
                    .Select(assetId => descriptors.GetValueOrDefault(assetId))
                    .OfType<AssetDescriptor>()
                    .Select(descriptor => new CoveredAsset(descriptor.Id, descriptor.AssetNumber, descriptor.AssetName))
            ],
            contract.RowVersion));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateAsync(
        int contractId,
        [FromBody] UpdateContractRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ContractName))
        {
            return TypedResults.Problem("A contract needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.EndDate < request.StartDate)
        {
            return TypedResults.Problem(
                "The end date cannot be before the start date.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        Contract? contract = await db.Set<Contract>()
            .FirstOrDefaultAsync(candidate => candidate.Id == contractId, cancellationToken)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return TypedResults.Problem("Contract not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (request.RowVersion is { Length: > 0 })
        {
            db.Entry(contract).Property(row => row.RowVersion).OriginalValue = request.RowVersion;
        }

        bool endDateMoved = contract.EndDate != request.EndDate;

        contract.ContractName = request.ContractName.Trim();
        contract.VendorId = request.VendorId;
        contract.StartDate = request.StartDate;
        contract.EndDate = request.EndDate;
        contract.ContractValue = request.ContractValue;
        contract.LicensedSeats = request.LicensedSeats;
        contract.AutoRenew = request.AutoRenew;
        contract.Remarks = request.Remarks;

        // Moving the end date reopens the reminder window, exactly as renewing
        // does. Without this, extending a contract by editing rather than
        // renewing it silently guarantees no further warnings.
        if (endDateMoved)
        {
            await db.Set<ContractReminderLog>()
                .Where(log => log.ContractId == contractId)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.Problem(
                "Somebody else changed this contract while you were editing it. Reload and try again.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Retires a contract.
    /// </summary>
    /// <remarks>
    /// Soft delete: an asset's history references the contract that covered it,
    /// and a hard delete either orphans those references or takes the history
    /// with it. The global query filter hides it from every list thereafter.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        int contractId,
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

        contract.IsDeleted = true;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> LinkAsync(
        int contractId,
        [FromBody] LinkAssetsRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IAssetStateWrites assetWrites,
        CancellationToken cancellationToken)
    {
        Contract? contract = await db.Set<Contract>()
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == contractId, cancellationToken)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return TypedResults.Problem("Contract not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (request.AssetIds.Count == 0)
        {
            return TypedResults.Problem("No assets were given.", statusCode: StatusCodes.Status400BadRequest);
        }

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync(request.AssetIds, cancellationToken)
            .ConfigureAwait(false);

        int[] unreachable =
        [
            .. request.AssetIds.Where(assetId =>
                !descriptors.TryGetValue(assetId, out AssetDescriptor? asset)
                || !caller.CanReachBranch(asset.CurrentLocationId))
        ];

        if (unreachable.Length > 0)
        {
            return TypedResults.Problem(
                $"{unreachable.Length} of those assets could not be found.",
                statusCode: StatusCodes.Status404NotFound);
        }

        HashSet<int> alreadyLinked = [.. await db.Set<ContractAsset>()
            .Where(link => link.ContractId == contractId)
            .Select(link => link.AssetId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        int[] toLink = [.. request.AssetIds.Distinct().Where(assetId => !alreadyLinked.Contains(assetId))];

        if (toLink.Length == 0)
        {
            // Everything asked for is already covered. The same end state, so
            // it succeeds rather than making a bulk caller diff the list first.
            return TypedResults.NoContent();
        }

        try
        {
            await db.ExecuteInTransactionAsync(async token =>
            {
                foreach (int assetId in toLink)
                {
                    db.Add(new ContractAsset
                    {
                        ContractId = contractId,
                        AssetId = assetId,
                        LinkedOnUtc = DateTime.UnixEpoch,
                    });

                    await assetWrites.AppendEventAsync(
                        assetId,
                        new AssetEventEntry(
                            "ContractLinked",
                            $"Covered by {contract.ContractNumber} ({contract.ContractName})",
                            ContractId: contractId),
                        token).ConfigureAwait(false);
                }

                return true;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                "One of those assets was linked by somebody else a moment ago.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UnlinkAsync(
        int contractId,
        int assetId,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        int removed = await db.Set<ContractAsset>()
            .Where(link => link.ContractId == contractId && link.AssetId == assetId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return removed == 0
            ? TypedResults.Problem("That asset is not on this contract.", statusCode: StatusCodes.Status404NotFound)
            : TypedResults.NoContent();
    }
}
