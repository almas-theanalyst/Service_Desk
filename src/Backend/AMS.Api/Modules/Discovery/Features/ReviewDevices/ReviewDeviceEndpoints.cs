using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Discovery.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Discovery.Features.ReviewDevices;

/// <summary>Which existing asset a discovered machine actually is.</summary>
public sealed record LinkDeviceRequest(int AssetId);

/// <summary>Details for registering a discovered machine as a new asset.</summary>
public sealed record RegisterDeviceRequest(string AssetNumber, int AssetCategoryId, int? LocationId);

/// <summary>Resolving the unregistered-device queue, and retiring agent keys.</summary>
/// <remarks>
/// Both outcomes are an administrator's decision, never the agent's. Registering
/// automatically from network discovery produces a register full of plausible
/// rows nobody entered, and a register nobody trusts is the same as none.
/// </remarks>
internal static class ReviewDeviceEndpoints
{
    public static RouteGroupBuilder MapReviewDevices(this RouteGroupBuilder group)
    {
        group.MapPost("/discovered/{deviceId:int}/link", LinkAsync)
             .RequireCapability(Capabilities.DeviceManage)
             .WithName("LinkDiscoveredDevice")
             .WithSummary("Say which existing asset a discovered machine is.");

        group.MapPost("/discovered/{deviceId:int}/register", RegisterAsync)
             .RequireCapability(Capabilities.DeviceManage)
             .WithName("RegisterDiscoveredDevice")
             .WithSummary("Register a discovered machine as a new asset.");

        group.MapPost("/keys/{keyId:int}/revoke", RevokeKeyAsync)
             .RequireCapability(Capabilities.DeviceManage)
             .WithName("RevokeAgentKey")
             .WithSummary("Revoke an agent key. Agents holding it stop reporting.");

        return group;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> LinkAsync(
        int deviceId,
        [FromBody] LinkDeviceRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IAssetInventoryWrites inventory,
        CancellationToken cancellationToken)
    {
        DiscoveredDevice? device = await LoadPendingAsync(db, deviceId, cancellationToken).ConfigureAwait(false);

        if (device is null)
        {
            return TypedResults.Problem("Device not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (device.Status != DiscoveredDeviceStatus.Pending)
        {
            return TypedResults.Problem(
                $"That device has already been {device.Status.ToString().ToLowerInvariant()}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([request.AssetId], cancellationToken)
            .ConfigureAwait(false);

        if (!descriptors.TryGetValue(request.AssetId, out AssetDescriptor? asset)
            || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        await db.ExecuteInTransactionAsync(async token =>
        {
            // Stamping the serial and hostname is what stops the machine
            // reappearing in the queue tomorrow: the agent matches on those, and
            // until they are on the asset the match keeps failing.
            await inventory.AdoptIdentityAsync(
                request.AssetId,
                device.SerialNumber,
                device.Hostname,
                token).ConfigureAwait(false);

            device.Status = DiscoveredDeviceStatus.Linked;
            device.LinkedAssetId = request.AssetId;

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<Created, ProblemHttpResult>> RegisterAsync(
        int deviceId,
        [FromBody] RegisterDeviceRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetInventoryWrites inventory,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.AssetNumber))
        {
            return TypedResults.Problem(
                "The new asset needs a number.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!caller.CanReachBranch(request.LocationId))
        {
            return TypedResults.Problem(
                "That branch is not one you can register assets in.",
                statusCode: StatusCodes.Status404NotFound);
        }

        DiscoveredDevice? device = await LoadPendingAsync(db, deviceId, cancellationToken).ConfigureAwait(false);

        if (device is null)
        {
            return TypedResults.Problem("Device not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (device.Status != DiscoveredDeviceStatus.Pending)
        {
            return TypedResults.Problem(
                $"That device has already been {device.Status.ToString().ToLowerInvariant()}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        int assetId;

        try
        {
            assetId = await db.ExecuteInTransactionAsync(async token =>
            {
                int created = await inventory.RegisterFromDiscoveryAsync(
                    new DiscoveredAssetRegistration(
                        request.AssetNumber.Trim(),
                        device.Hostname,
                        device.SerialNumber,
                        device.Manufacturer,
                        device.Model,
                        device.OperatingSystem,
                        request.AssetCategoryId,
                        request.LocationId),
                    token).ConfigureAwait(false);

                device.Status = DiscoveredDeviceStatus.Registered;
                device.LinkedAssetId = created;

                return created;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created($"/api/assets/{assetId}");
    }

    /// <summary>
    /// Revokes an agent key.
    /// </summary>
    /// <remarks>
    /// Every machine carrying it stops reporting immediately, which is the point
    /// — a leaked rollout key is revoked once rather than reinstalled everywhere.
    /// The row stays so the audit shows the key existed and when it stopped.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> RevokeKeyAsync(
        int keyId,
        AmsDbContext db,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AgentApiKey? key = await db.Set<AgentApiKey>()
            .FirstOrDefaultAsync(candidate => candidate.Id == keyId, cancellationToken)
            .ConfigureAwait(false);

        if (key is null)
        {
            return TypedResults.Problem("Key not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (key.RevokedOnUtc is not null)
        {
            return TypedResults.Problem(
                "That key has already been revoked.",
                statusCode: StatusCodes.Status409Conflict);
        }

        key.RevokedOnUtc = clock.UtcNow;
        key.IsActive = false;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static Task<DiscoveredDevice?> LoadPendingAsync(
        AmsDbContext db,
        int deviceId,
        CancellationToken cancellationToken) =>
        db.Set<DiscoveredDevice>().FirstOrDefaultAsync(device => device.Id == deviceId, cancellationToken);
}
