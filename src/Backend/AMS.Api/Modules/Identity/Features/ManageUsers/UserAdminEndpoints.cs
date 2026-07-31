using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Identity.Features.ManageUsers;

/// <summary>A user account as the administration screen lists it.</summary>
public sealed record UserRow(
    int Id,
    string Username,
    string DisplayName,
    int? EmployeeId,
    bool IsActive,
    bool IsLocked,
    bool MustChangePassword,
    bool MfaEnabled,
    bool HasAllBranches,
    DateTime? LastLoginOnUtc,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<int> BranchIds,
    IReadOnlyCollection<string> GrantedOverrides,
    IReadOnlyCollection<string> DeniedOverrides);

/// <summary>A new account.</summary>
public sealed record CreateUserRequest(
    string Username,
    string DisplayName,
    string TemporaryPassword,
    int? EmployeeId,
    bool HasAllBranches);

/// <summary>Which role to add or remove.</summary>
public sealed record RoleMembershipRequest(int RoleId);

/// <summary>The complete branch reach to set. Replaces whatever was there.</summary>
public sealed record SetBranchesRequest(IReadOnlyCollection<int> BranchIds, bool HasAllBranches);

/// <summary>A per-user exception to what the roles grant.</summary>
public sealed record SetOverrideRequest(string Capability, bool IsGranted, string? Reason);

/// <summary>A newly issued temporary password.</summary>
public sealed record ResetPasswordRequest(string TemporaryPassword);

/// <summary>
/// Administering accounts: roles, branch reach and per-user overrides.
/// </summary>
/// <remarks>
/// Changes here take effect at the user's <em>next sign-in</em>, because the
/// capability set is resolved once and carried in the token. That is the trade
/// recorded in ARCHITECTURE §3.2 — every authorisation check is a claim lookup
/// rather than a database round trip, and the cost is this latency. Locking an
/// account is the exception worth knowing about: it stops the next sign-in but
/// does not invalidate a token already issued.
/// </remarks>
internal static class UserAdminEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    private const int MinimumPasswordLength = 12;

    public static RouteGroupBuilder MapUserAdmin(this RouteGroupBuilder group)
    {
        group.MapGet("/users", ListAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("ListUsers")
             .WithSummary("Accounts with their roles, branches and overrides.");

        group.MapPost("/users", CreateAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("CreateUser")
             .WithSummary("Create an account with a temporary password.");

        group.MapPost("/users/{userId:int}/roles", AddRoleAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("AddUserRole")
             .WithSummary("Give a user a role.");

        group.MapDelete("/users/{userId:int}/roles/{roleId:int}", RemoveRoleAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("RemoveUserRole")
             .WithSummary("Take a role away from a user.");

        group.MapPut("/users/{userId:int}/branches", SetBranchesAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("SetUserBranches")
             .WithSummary("Replace a user's branch reach.");

        group.MapPut("/users/{userId:int}/overrides", SetOverrideAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("SetUserOverride")
             .WithSummary("Grant or deny one capability for one user.");

        group.MapDelete("/users/{userId:int}/overrides/{capability}", ClearOverrideAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("ClearUserOverride")
             .WithSummary("Remove an override, restoring what the roles say.");

        group.MapPost("/users/{userId:int}/lock", LockAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("LockUser")
             .WithSummary("Lock an account.");

        group.MapPost("/users/{userId:int}/unlock", UnlockAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("UnlockUser")
             .WithSummary("Unlock an account and clear its failed attempts.");

        group.MapPost("/users/{userId:int}/reset-password", ResetPasswordAsync)
             .RequireCapability(Capabilities.UserManage)
             .WithName("ResetUserPassword")
             .WithSummary("Set a temporary password the user must change.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<UserRow>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<User> users = await db.Set<User>()
            .AsNoTracking()
            .AsSplitQuery()
            .Include(user => user.Roles).ThenInclude(membership => membership.Role)
            .Include(user => user.Branches)
            .Include(user => user.CapabilityOverrides)
            .OrderBy(user => user.Username)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        UserRow[] rows =
        [
            .. users.Select(user => new UserRow(
                user.Id,
                user.Username,
                user.DisplayName,
                user.EmployeeId,
                user.IsActive,
                user.IsLocked,
                user.MustChangePassword,
                user.MfaEnabled,
                user.HasAllBranches,
                user.LastLoginOnUtc,
                [.. user.Roles.Select(membership => membership.Role!.RoleName).Order(StringComparer.Ordinal)],
                [.. user.Branches.Select(branch => branch.LocationId)],
                [.. user.CapabilityOverrides.Where(entry => entry.IsGranted).Select(entry => entry.CapabilityName)],
                [.. user.CapabilityOverrides.Where(entry => !entry.IsGranted).Select(entry => entry.CapabilityName)]))
        ];

        return TypedResults.Ok<IReadOnlyCollection<UserRow>>(rows);
    }

    private static async Task<Results<Created<UserRow>, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateUserRequest request,
        AmsDbContext db,
        IPasswordHasher<object> hasher,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.DisplayName))
        {
            return TypedResults.Problem(
                "An account needs a username and a display name.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (string.IsNullOrWhiteSpace(request.TemporaryPassword)
            || request.TemporaryPassword.Length < MinimumPasswordLength)
        {
            return TypedResults.Problem(
                $"The temporary password must be at least {MinimumPasswordLength} characters.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        User user = new()
        {
            Username = request.Username.Trim(),
            DisplayName = request.DisplayName.Trim(),
            EmployeeId = request.EmployeeId,
            HasAllBranches = request.HasAllBranches,
            // Temporary by definition. The change-password endpoint is what
            // clears this, and without it the account would be told to change a
            // password it had no way to change.
            MustChangePassword = true,
            IsActive = true,
        };

        user.PasswordHash = hasher.HashPassword(user, request.TemporaryPassword);

        db.Add(user);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            // Either the username is taken or that employee already has a login.
            // The employee link is 1:1 by design — two accounts for one person
            // makes "my assets" ambiguous.
            return TypedResults.Problem(
                "That username is taken, or that employee already has an account.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/identity/users/{user.Id}",
            new UserRow(user.Id, user.Username, user.DisplayName, user.EmployeeId, true, false, true, false,
                user.HasAllBranches, null, [], [], [], []));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> AddRoleAsync(
        int userId,
        [FromBody] RoleMembershipRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.Set<User>().AnyAsync(user => user.Id == userId, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.Problem("User not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (!await db.Set<Role>().AnyAsync(role => role.Id == request.RoleId, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.Problem("Role not found.", statusCode: StatusCodes.Status404NotFound);
        }

        bool alreadyHeld = await db.Set<UserRole>()
            .AnyAsync(membership => membership.UserId == userId && membership.RoleId == request.RoleId, cancellationToken)
            .ConfigureAwait(false);

        // Adding a role somebody already holds is the same end state, so it
        // succeeds quietly rather than making the caller check first.
        if (!alreadyHeld)
        {
            db.Add(new UserRole { UserId = userId, RoleId = request.RoleId });

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return TypedResults.NoContent();
    }

    private static async Task<NoContent> RemoveRoleAsync(
        int userId,
        int roleId,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Set<UserRole>()
            .Where(membership => membership.UserId == userId && membership.RoleId == roleId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SetBranchesAsync(
        int userId,
        [FromBody] SetBranchesRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        // Loaded without its branches on purpose. ExecuteDelete removes them
        // from the database but leaves any tracked copies attached, and adding a
        // row with the same key then collides with the ghost — which silently
        // produced an empty branch list instead of the requested one.
        User? user = await db.Set<User>()
            .FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return TypedResults.Problem("User not found.", statusCode: StatusCodes.Status404NotFound);
        }

        // Replace rather than merge. Branch reach is a set, and an endpoint that
        // only added would make removing one impossible without a second verb.
        await db.Set<UserBranch>()
            .Where(branch => branch.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        user.HasAllBranches = request.HasAllBranches;

        if (!request.HasAllBranches)
        {
            foreach (int branchId in request.BranchIds.Distinct())
            {
                db.Add(new UserBranch { UserId = userId, LocationId = branchId });
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SetOverrideAsync(
        int userId,
        [FromBody] SetOverrideRequest request,
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        if (!Capabilities.All.Contains(request.Capability))
        {
            return TypedResults.Problem(
                $"'{request.Capability}' is not a known capability.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!await db.Set<User>().AnyAsync(user => user.Id == userId, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.Problem("User not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (userId == caller.UserId && !request.IsGranted && request.Capability == Capabilities.UserManage)
        {
            // Denying yourself the ability to administer users locks everyone
            // out of user administration if you are the only administrator.
            return TypedResults.Problem(
                "You cannot deny yourself user administration.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        UserCapabilityOverride? existing = await db.Set<UserCapabilityOverride>()
            .FirstOrDefaultAsync(
                entry => entry.UserId == userId && entry.CapabilityName == request.Capability,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            db.Add(new UserCapabilityOverride
            {
                UserId = userId,
                CapabilityName = request.Capability,
                IsGranted = request.IsGranted,
                Reason = request.Reason,
            });
        }
        else
        {
            existing.IsGranted = request.IsGranted;
            existing.Reason = request.Reason;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<NoContent> ClearOverrideAsync(
        int userId,
        string capability,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Set<UserCapabilityOverride>()
            .Where(entry => entry.UserId == userId && entry.CapabilityName == capability)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> LockAsync(
        int userId,
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        if (userId == caller.UserId)
        {
            return TypedResults.Problem(
                "You cannot lock your own account.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        return await SetLockAsync(userId, locked: true, db, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UnlockAsync(
        int userId,
        AmsDbContext db,
        CancellationToken cancellationToken) =>
        await SetLockAsync(userId, locked: false, db, cancellationToken).ConfigureAwait(false);

    private static async Task<Results<NoContent, ProblemHttpResult>> SetLockAsync(
        int userId,
        bool locked,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        User? user = await db.Set<User>()
            .FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return TypedResults.Problem("User not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (user.IsLocked == locked)
        {
            return TypedResults.Problem(
                locked ? "That account is already locked." : "That account is not locked.",
                statusCode: StatusCodes.Status409Conflict);
        }

        user.IsLocked = locked;

        if (!locked)
        {
            // Unlocking without clearing the counter locks the account again on
            // the next mistyped password.
            user.FailedLoginAttempts = 0;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ResetPasswordAsync(
        int userId,
        [FromBody] ResetPasswordRequest request,
        AmsDbContext db,
        IPasswordHasher<object> hasher,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TemporaryPassword)
            || request.TemporaryPassword.Length < MinimumPasswordLength)
        {
            return TypedResults.Problem(
                $"The temporary password must be at least {MinimumPasswordLength} characters.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        User? user = await db.Set<User>()
            .FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return TypedResults.Problem("User not found.", statusCode: StatusCodes.Status404NotFound);
        }

        user.PasswordHash = hasher.HashPassword(user, request.TemporaryPassword);
        user.MustChangePassword = true;
        user.IsLocked = false;
        user.FailedLoginAttempts = 0;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
