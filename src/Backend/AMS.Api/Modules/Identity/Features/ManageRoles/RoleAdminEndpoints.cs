using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Identity.Features.ManageRoles;

/// <summary>A role and the capabilities currently granted to it.</summary>
public sealed record RoleDetail(
    int Id,
    string RoleName,
    string? Description,
    bool IsSystemRole,
    bool IsActive,
    int MemberCount,
    IReadOnlyCollection<string> Capabilities);

/// <summary>One capability in the vocabulary, for the role editor's checklist.</summary>
public sealed record CapabilityDetail(string Name, string Module, string? Description);

/// <summary>Which capability to add to or remove from a role.</summary>
public sealed record RoleCapabilityRequest(string Capability);

/// <summary>New role details.</summary>
public sealed record CreateRoleRequest(string RoleName, string? Description);

/// <summary>
/// Role administration: create roles, and grant or revoke any capability on any
/// role.
/// </summary>
/// <remarks>
/// Capabilities are rows, not compiled-in role definitions, so "take approve
/// away from BranchAdmin" is an administrator's action rather than a release.
/// System roles can be re-granted but not deleted — history references them by
/// name.
/// </remarks>
internal static class RoleAdminEndpoints
{
    public static RouteGroupBuilder MapRoleAdmin(this RouteGroupBuilder group)
    {
        group.MapGet("/roles", ListAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("ListRoles")
             .WithSummary("Roles with their granted capabilities.");

        group.MapGet("/capabilities", ListCapabilitiesAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("ListCapabilities")
             .WithSummary("The capability vocabulary, grouped by module.");

        group.MapPost("/roles", CreateAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("CreateRole")
             .WithSummary("Create a role.");

        group.MapPost("/roles/{roleId:int}/capabilities", GrantAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("GrantRoleCapability")
             .WithSummary("Grant a capability to a role.");

        group.MapDelete("/roles/{roleId:int}/capabilities/{capability}", RevokeAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("RevokeRoleCapability")
             .WithSummary("Revoke a capability from a role.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<RoleDetail>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<RoleDetail> roles = await db.Set<Role>()
            .AsNoTracking()
            .OrderBy(role => role.RoleName)
            .Select(role => new RoleDetail(
                role.Id,
                role.RoleName,
                role.Description,
                role.IsSystemRole,
                role.IsActive,
                db.Set<UserRole>().Count(membership => membership.RoleId == role.Id),
                role.Capabilities.Select(grant => grant.CapabilityName).ToList()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<RoleDetail>>(roles);
    }

    private static async Task<Ok<IReadOnlyCollection<CapabilityDetail>>> ListCapabilitiesAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<CapabilityDetail> capabilities = await db.Set<Capability>()
            .AsNoTracking()
            .OrderBy(capability => capability.Module)
            .ThenBy(capability => capability.Name)
            .Select(capability => new CapabilityDetail(capability.Name, capability.Module, capability.Description))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<CapabilityDetail>>(capabilities);
    }

    private static async Task<Results<Created<RoleDetail>, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateRoleRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RoleName))
        {
            return TypedResults.Problem("Role name is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        bool exists = await db.Set<Role>()
            .AnyAsync(role => role.RoleName == request.RoleName, cancellationToken)
            .ConfigureAwait(false);

        if (exists)
        {
            return TypedResults.Problem(
                $"A role named '{request.RoleName}' already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        Role role = new()
        {
            RoleName = request.RoleName.Trim(),
            Description = request.Description,
            IsSystemRole = false,
            IsActive = true,
        };

        db.Add(role);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Created(
            $"/api/identity/roles/{role.Id}",
            new RoleDetail(role.Id, role.RoleName, role.Description, false, true, 0, []));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> GrantAsync(
        int roleId,
        [FromBody] RoleCapabilityRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (!Common.Auth.Capabilities.All.Contains(request.Capability))
        {
            return TypedResults.Problem(
                $"'{request.Capability}' is not a known capability.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        bool roleExists = await db.Set<Role>()
            .AnyAsync(role => role.Id == roleId, cancellationToken)
            .ConfigureAwait(false);

        if (!roleExists)
        {
            return TypedResults.Problem("Role not found.", statusCode: StatusCodes.Status404NotFound);
        }

        bool alreadyGranted = await db.Set<RoleCapability>()
            .AnyAsync(
                grant => grant.RoleId == roleId && grant.CapabilityName == request.Capability,
                cancellationToken)
            .ConfigureAwait(false);

        // Granting what is already granted is the same end state, so it succeeds
        // quietly rather than making the caller check first.
        if (!alreadyGranted)
        {
            db.Add(new RoleCapability { RoleId = roleId, CapabilityName = request.Capability });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return TypedResults.NoContent();
    }

    private static async Task<NoContent> RevokeAsync(
        int roleId,
        string capability,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Set<RoleCapability>()
            .Where(grant => grant.RoleId == roleId && grant.CapabilityName == capability)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
