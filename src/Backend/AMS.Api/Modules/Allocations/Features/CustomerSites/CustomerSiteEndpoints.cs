using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Allocations.Domain;
using AMS.Api.Modules.Assets.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Allocations.Features.CustomerSites;

/// <summary>A customer or project site, with how much is installed there.</summary>
public sealed record SiteRow(
    int Id,
    string SiteName,
    string? City,
    decimal? Latitude,
    decimal? Longitude,
    bool IsActive,
    int InstalledAssetCount);

/// <summary>A site to create or edit.</summary>
public sealed record SaveSiteRequest(
    string SiteName,
    string? City,
    string? Address,
    decimal? Latitude,
    decimal? Longitude);

/// <summary>Which asset to install where.</summary>
public sealed record MapAssetRequest(int AssetId, int CustomerSiteId);

/// <summary>
/// Where installed assets physically live, when that is a customer site rather
/// than a branch.
/// </summary>
/// <remarks>
/// An asset is installed at one site at a time, enforced by a filtered unique
/// index. Two live mappings would make "where is that lift controller" have two
/// answers, which is the question the whole feature exists to answer.
/// </remarks>
internal static class CustomerSiteEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapCustomerSites(this RouteGroupBuilder group)
    {
        group.MapGet("/customer-sites", ListAsync)
             .RequireCapability(Capabilities.AcknowledgementManage)
             .WithName("ListCustomerSites")
             .WithSummary("Customer sites with their installed counts.");

        group.MapPost("/customer-sites", CreateAsync)
             .RequireCapability(Capabilities.AcknowledgementManage)
             .WithName("CreateCustomerSite")
             .WithSummary("Add a customer site.");

        group.MapPost("/site-mappings", MapAssetAsync)
             .RequireCapability(Capabilities.AcknowledgementManage)
             .WithName("MapAssetToSite")
             .WithSummary("Record an asset as installed at a site.");

        group.MapPost("/site-mappings/{mappingId:int}/remove", RemoveMappingAsync)
             .RequireCapability(Capabilities.AcknowledgementManage)
             .WithName("RemoveSiteMapping")
             .WithSummary("Record an asset as removed from its site.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<SiteRow>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<SiteRow> rows = await db.Set<CustomerSite>()
            .AsNoTracking()
            .OrderBy(site => site.SiteName)
            .Select(site => new SiteRow(
                site.Id,
                site.SiteName,
                site.City,
                site.Latitude,
                site.Longitude,
                site.IsActive,
                db.Set<AssetSiteMapping>().Count(mapping =>
                    mapping.CustomerSiteId == site.Id && mapping.RemovedOnUtc == null)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<SiteRow>>(rows);
    }

    private static async Task<Results<Created<SiteRow>, ProblemHttpResult>> CreateAsync(
        [FromBody] SaveSiteRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SiteName))
        {
            return TypedResults.Problem("A site needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.Latitude is { } latitude && latitude is < -90 or > 90)
        {
            return TypedResults.Problem(
                "Latitude must be between -90 and 90.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.Longitude is { } longitude && longitude is < -180 or > 180)
        {
            return TypedResults.Problem(
                "Longitude must be between -180 and 180.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        CustomerSite site = new()
        {
            SiteName = request.SiteName.Trim(),
            City = request.City,
            Address = request.Address,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
        };

        db.Add(site);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Created(
            $"/api/allocations/customer-sites/{site.Id}",
            new SiteRow(site.Id, site.SiteName, site.City, site.Latitude, site.Longitude, site.IsActive, 0));
    }

    private static async Task<Results<Created, ProblemHttpResult>> MapAssetAsync(
        [FromBody] MapAssetRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IAssetStateWrites assetWrites,
        IClock clock,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([request.AssetId], cancellationToken)
            .ConfigureAwait(false);

        if (!descriptors.TryGetValue(request.AssetId, out AssetDescriptor? asset)
            || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        CustomerSite? site = await db.Set<CustomerSite>()
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.CustomerSiteId, cancellationToken)
            .ConfigureAwait(false);

        if (site is null)
        {
            return TypedResults.Problem("Site not found.", statusCode: StatusCodes.Status404NotFound);
        }

        try
        {
            await db.ExecuteInTransactionAsync(async token =>
            {
                db.Add(new AssetSiteMapping
                {
                    AssetId = request.AssetId,
                    CustomerSiteId = request.CustomerSiteId,
                    MappedOnUtc = clock.UtcNow,
                });

                await assetWrites.AppendEventAsync(
                    request.AssetId,
                    new AssetEventEntry("SiteInstalled", $"Installed at {site.SiteName}"),
                    token).ConfigureAwait(false);

                return true;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                "That asset is already installed at a site. Remove it from there first.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created("/api/allocations/site-mappings");
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RemoveMappingAsync(
        int mappingId,
        AmsDbContext db,
        IAssetStateWrites assetWrites,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AssetSiteMapping? mapping = await db.Set<AssetSiteMapping>()
            .Include(row => row.CustomerSite)
            .FirstOrDefaultAsync(row => row.Id == mappingId, cancellationToken)
            .ConfigureAwait(false);

        if (mapping is null)
        {
            return TypedResults.Problem("Mapping not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (mapping.RemovedOnUtc is not null)
        {
            return TypedResults.Problem(
                "That asset has already been removed from the site.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await db.ExecuteInTransactionAsync(async token =>
        {
            mapping.RemovedOnUtc = clock.UtcNow;

            await assetWrites.AppendEventAsync(
                mapping.AssetId,
                new AssetEventEntry("SiteRemoved", $"Removed from {mapping.CustomerSite?.SiteName ?? "site"}"),
                token).ConfigureAwait(false);

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
