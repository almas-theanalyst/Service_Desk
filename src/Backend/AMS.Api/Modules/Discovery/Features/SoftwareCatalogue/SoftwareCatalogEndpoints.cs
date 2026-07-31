using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Discovery.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Discovery.Features.SoftwareCatalogue;

/// <summary>One catalogued title, with how many machines it is on.</summary>
public sealed record SoftwareCatalogRow(
    int Id,
    string SoftwareName,
    string? Publisher,
    int? LicensedSeats,
    int? ContractId,
    bool IsBlacklisted,
    bool IsActive,
    int InstalledCount);

/// <summary>What an administrator is cataloguing or changing.</summary>
public sealed record SoftwareCatalogRequest(
    string SoftwareName,
    string? Publisher,
    int? LicensedSeats,
    int? ContractId,
    bool IsBlacklisted,
    bool IsActive);

/// <summary>The licence register the compliance report is measured against.</summary>
/// <remarks>
/// Deliberately separate from what the agents report. The agents say what is
/// installed; this says what was bought. Keeping them apart is the whole point —
/// a compliance report built from one table can only ever agree with itself.
/// </remarks>
internal static class SoftwareCatalogEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapSoftwareCatalog(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync)
             .RequireCapability(Capabilities.DeviceView)
             .WithName("ListSoftwareCatalog")
             .WithSummary("Catalogued titles with licensed seats and current install counts.");

        group.MapPost("/", CreateAsync)
             .RequireCapability(Capabilities.DeviceManage)
             .WithName("CreateSoftwareCatalogEntry")
             .WithSummary("Catalogue a title.");

        group.MapPut("/{entryId:int}", UpdateAsync)
             .RequireCapability(Capabilities.DeviceManage)
             .WithName("UpdateSoftwareCatalogEntry")
             .WithSummary("Change a catalogued title's seats, contract or blacklist flag.");

        group.MapDelete("/{entryId:int}", DeactivateAsync)
             .RequireCapability(Capabilities.DeviceManage)
             .WithName("DeactivateSoftwareCatalogEntry")
             .WithSummary("Deactivate a catalogued title. History is kept.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<SoftwareCatalogRow>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken,
        [FromQuery] bool includeInactive = false)
    {
        IQueryable<SoftwareCatalog> query = db.Set<SoftwareCatalog>().AsNoTracking();

        if (!includeInactive)
        {
            query = query.Where(entry => entry.IsActive);
        }

        // The install count comes from the agents' own table, joined by name.
        // There is no foreign key between them and there should not be: a title
        // can be installed long before anybody catalogues it, and that gap is
        // exactly what the compliance report exists to show.
        List<SoftwareCatalogRow> rows = await query
            .OrderBy(entry => entry.SoftwareName)
            .Select(entry => new SoftwareCatalogRow(
                entry.Id,
                entry.SoftwareName,
                entry.Publisher,
                entry.LicensedSeats,
                entry.ContractId,
                entry.IsBlacklisted,
                entry.IsActive,
                db.Set<AssetInstalledSoftware>()
                  .Count(installed => installed.SoftwareName == entry.SoftwareName && !installed.IsRemoved)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<SoftwareCatalogRow>>(rows);
    }

    private static async Task<Results<Created<SoftwareCatalogRow>, ProblemHttpResult>> CreateAsync(
        [FromBody] SoftwareCatalogRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        string? invalid = Validate(request);

        if (invalid is not null)
        {
            return TypedResults.Problem(invalid, statusCode: StatusCodes.Status400BadRequest);
        }

        SoftwareCatalog entry = new()
        {
            SoftwareName = request.SoftwareName.Trim(),
            Publisher = request.Publisher?.Trim(),
            LicensedSeats = request.LicensedSeats,
            ContractId = request.ContractId,
            IsBlacklisted = request.IsBlacklisted,
            IsActive = request.IsActive,
        };

        db.Add(entry);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (IsDuplicateName(exception))
        {
            // The unique index on the name is the arbiter, not a prior SELECT.
            // Two administrators cataloguing the same title at once both pass a
            // check-then-insert; only one passes the index.
            return TypedResults.Problem(
                $"{request.SoftwareName} is already catalogued.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/software-catalog/{entry.Id}",
            new SoftwareCatalogRow(
                entry.Id,
                entry.SoftwareName,
                entry.Publisher,
                entry.LicensedSeats,
                entry.ContractId,
                entry.IsBlacklisted,
                entry.IsActive,
                0));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateAsync(
        int entryId,
        [FromBody] SoftwareCatalogRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        string? invalid = Validate(request);

        if (invalid is not null)
        {
            return TypedResults.Problem(invalid, statusCode: StatusCodes.Status400BadRequest);
        }

        SoftwareCatalog? entry = await db.Set<SoftwareCatalog>()
            .FirstOrDefaultAsync(candidate => candidate.Id == entryId, cancellationToken)
            .ConfigureAwait(false);

        if (entry is null)
        {
            return TypedResults.Problem("Catalogue entry not found.", statusCode: StatusCodes.Status404NotFound);
        }

        entry.SoftwareName = request.SoftwareName.Trim();
        entry.Publisher = request.Publisher?.Trim();
        entry.LicensedSeats = request.LicensedSeats;
        entry.ContractId = request.ContractId;
        entry.IsBlacklisted = request.IsBlacklisted;
        entry.IsActive = request.IsActive;

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (IsDuplicateName(exception))
        {
            return TypedResults.Problem(
                $"{request.SoftwareName} is already catalogued.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Deactivates rather than deletes.
    /// </summary>
    /// <remarks>
    /// A licence that was held last year is part of the answer to "were we
    /// compliant in March", and deleting the row removes the evidence rather
    /// than the obligation.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> DeactivateAsync(
        int entryId,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        SoftwareCatalog? entry = await db.Set<SoftwareCatalog>()
            .FirstOrDefaultAsync(candidate => candidate.Id == entryId, cancellationToken)
            .ConfigureAwait(false);

        if (entry is null)
        {
            return TypedResults.Problem("Catalogue entry not found.", statusCode: StatusCodes.Status404NotFound);
        }

        entry.IsActive = false;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static string? Validate(SoftwareCatalogRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.SoftwareName))
        {
            return "The title needs a name.";
        }

        // Zero seats is a real answer — a blacklisted title is licensed for
        // nobody — but a negative count is a typo that would read as compliant.
        return request.LicensedSeats < 0
            ? "Licensed seats cannot be negative."
            : null;
    }

    private static bool IsDuplicateName(DbUpdateException exception) =>
        exception.InnerException is SqlException sql
        && sql.Number is UniqueIndexViolation or UniqueConstraintViolation;
}
