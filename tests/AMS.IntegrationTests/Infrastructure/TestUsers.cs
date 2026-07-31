using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AMS.IntegrationTests.Infrastructure;

/// <summary>
/// Creates users with exactly the roles and branch reach a test needs.
/// </summary>
/// <remarks>
/// Real rows, signed in through the real endpoint, rather than hand-minted
/// tokens. A forged token proves the middleware accepts what the test wrote; a
/// real sign-in proves the resolution path — role union, overrides, branch
/// claims — produces what the test expects. Those are different assertions, and
/// only the second one is worth making.
/// </remarks>
public static class TestUsers
{
    /// <summary>The password every test user gets. Only ever exists in a throwaway database.</summary>
    public const string Password = "integration-test-password";

    /// <summary>
    /// Creates a user holding the given roles, scoped to the given branches.
    /// </summary>
    /// <param name="factory">The host, for its services and database.</param>
    /// <param name="username">Unique per test — the suite shares one database.</param>
    /// <param name="roles">Role names, which must already exist.</param>
    /// <param name="branchIds">Branches the user may act in. Ignored when <paramref name="allBranches"/> is true.</param>
    /// <param name="allBranches">Grants reach to every branch, present and future.</param>
    /// <param name="employeeCode">Links the login to an employee, for the "my assets" paths.</param>
    /// <param name="denied">Capabilities taken away regardless of what the roles grant.</param>
    /// <param name="granted">Capabilities added on top of the roles.</param>
    public static async Task CreateAsync(
        AmsApiFactory factory,
        string username,
        IReadOnlyCollection<string> roles,
        IReadOnlyCollection<int>? branchIds = null,
        bool allBranches = false,
        string? employeeCode = null,
        IReadOnlyCollection<string>? denied = null,
        IReadOnlyCollection<string>? granted = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(roles);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

        AmsDbContext db = scope.ServiceProvider.GetRequiredService<AmsDbContext>();
        IPasswordHasher<object> hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<object>>();

        if (await db.Set<User>().AnyAsync(user => user.Username == username).ConfigureAwait(false))
        {
            return;
        }

        int? employeeId = null;

        if (employeeCode is not null)
        {
            employeeId = await db.Set<AMS.Api.Modules.Organization.Domain.Employee>()
                .Where(employee => employee.EmployeeCode == employeeCode)
                .Select(employee => (int?)employee.Id)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);
        }

        User created = new()
        {
            Username = username,
            DisplayName = username,
            EmployeeId = employeeId,
            HasAllBranches = allBranches,
            IsActive = true,
        };

        created.PasswordHash = hasher.HashPassword(created, Password);

        db.Add(created);
        await db.SaveChangesAsync().ConfigureAwait(false);

        foreach (string roleName in roles)
        {
            int roleId = await db.Set<Role>()
                .Where(role => role.RoleName == roleName)
                .Select(role => role.Id)
                .FirstAsync()
                .ConfigureAwait(false);

            db.Add(new UserRole { UserId = created.Id, RoleId = roleId });
        }

        foreach (int branchId in branchIds ?? [])
        {
            db.Add(new UserBranch { UserId = created.Id, LocationId = branchId });
        }

        foreach (string capability in denied ?? [])
        {
            db.Add(new UserCapabilityOverride
            {
                UserId = created.Id,
                CapabilityName = capability,
                IsGranted = false,
                Reason = "integration test",
            });
        }

        foreach (string capability in granted ?? [])
        {
            db.Add(new UserCapabilityOverride
            {
                UserId = created.Id,
                CapabilityName = capability,
                IsGranted = true,
                Reason = "integration test",
            });
        }

        await db.SaveChangesAsync().ConfigureAwait(false);
    }

    /// <summary>Creates a user and returns a client already signed in as them.</summary>
    public static async Task<HttpClient> CreateAndSignInAsync(
        AmsApiFactory factory,
        string username,
        IReadOnlyCollection<string> roles,
        IReadOnlyCollection<int>? branchIds = null,
        bool allBranches = false,
        string? employeeCode = null,
        IReadOnlyCollection<string>? denied = null,
        IReadOnlyCollection<string>? granted = null)
    {
        ArgumentNullException.ThrowIfNull(factory);

        await CreateAsync(factory, username, roles, branchIds, allBranches, employeeCode, denied, granted)
            .ConfigureAwait(false);

        return await factory.CreateClientAsync(username, Password).ConfigureAwait(false);
    }
}

/// <summary>Role names, so tests do not spell them by hand.</summary>
public static class TestRoles
{
    public const string SuperAdmin = WellKnownRoles.SuperAdmin;
    public const string BranchAdmin = WellKnownRoles.BranchAdmin;
    public const string Technician = WellKnownRoles.Technician;
    public const string Employee = WellKnownRoles.Employee;
}
