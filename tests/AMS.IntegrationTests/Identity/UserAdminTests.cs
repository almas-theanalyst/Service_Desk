using System.Net;
using System.Net.Http.Json;
using AMS.Api.Common.Auth;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Identity;

/// <summary>Account administration: roles, branches, overrides and the password lifecycle.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class UserAdminTests(AmsApiFactory factory)
{
    private const string TemporaryPassword = "temporary-password-1";

    private sealed record UserRow(
        int Id,
        string Username,
        string DisplayName,
        bool IsActive,
        bool IsLocked,
        bool MustChangePassword,
        bool HasAllBranches,
        IReadOnlyCollection<string> Roles,
        IReadOnlyCollection<int> BranchIds,
        IReadOnlyCollection<string> GrantedOverrides,
        IReadOnlyCollection<string> DeniedOverrides);

    private sealed record SignInResponse(string Token, IReadOnlyCollection<string> Capabilities, bool MustChangePassword);

    [Fact]
    public async Task Create_MakesAnAccountThatMustChangeItsPassword()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        UserRow created = await CreateUserAsync(client, "ua-new-user");

        created.MustChangePassword.ShouldBeTrue();

        // The account can sign in, and is told to change its password. The
        // change-password endpoint is what makes that instruction actionable.
        using HttpClient anonymous = factory.CreateAnonymousClient();

        SignInResponse? signIn = await (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-new-user", password = TemporaryPassword }))
            .Content.ReadFromJsonAsync<SignInResponse>();

        signIn.ShouldNotBeNull();
        signIn.MustChangePassword.ShouldBeTrue();
    }

    [Fact]
    public async Task Create_WithADuplicateUsername_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await CreateUserAsync(client, "ua-duplicate");

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/identity/users"), NewUser("ua-duplicate"));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_WithATooShortTemporaryPassword_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/users"),
            new
            {
                username = "ua-short-password",
                displayName = "Short",
                temporaryPassword = "abc",
                employeeId = (int?)null,
                hasAllBranches = true,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AddRole_TakesEffectAtTheNextSignInNotOnTheExistingToken()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(client: admin, username: "ua-role-timing");

        int technicianId = await RoleIdAsync(WellKnownRoles.Technician);

        using HttpResponseMessage added = await admin.PostAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/roles"), new { roleId = technicianId });

        added.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // A fresh sign-in carries the new capability. This pins the documented
        // trade: resolution happens once, at sign-in, so a role change costs a
        // re-authentication rather than a database round trip per request.
        using HttpClient anonymous = factory.CreateAnonymousClient();

        SignInResponse? signIn = await (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-role-timing", password = TemporaryPassword }))
            .Content.ReadFromJsonAsync<SignInResponse>();

        signIn!.Capabilities.ShouldContain(Capabilities.AssetView);
    }

    [Fact]
    public async Task AddRole_Twice_SucceedsQuietly()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-role-twice");
        int roleId = await RoleIdAsync(WellKnownRoles.Employee);

        await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/roles"), new { roleId });

        // The same end state, so it does not complain — the caller should not
        // have to check first.
        (await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/roles"), new { roleId }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AddRole_ForAnUnknownUserOrRole_ReturnsNotFound()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-role-404");

        (await admin.PostAsJsonAsync(Url("/api/identity/users/999999/roles"), new { roleId = 1 }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/roles"), new { roleId = 999999 }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemoveRole_RemovesTheCapabilityAtTheNextSignIn()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-role-remove");
        int technicianId = await RoleIdAsync(WellKnownRoles.Technician);

        await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/roles"), new { roleId = technicianId });
        await admin.DeleteAsync(Url($"/api/identity/users/{user.Id}/roles/{technicianId}"));

        using HttpClient anonymous = factory.CreateAnonymousClient();

        SignInResponse? signIn = await (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-role-remove", password = TemporaryPassword }))
            .Content.ReadFromJsonAsync<SignInResponse>();

        signIn!.Capabilities.ShouldNotContain(Capabilities.AssetView);
    }

    [Fact]
    public async Task SetBranches_ReplacesTheReachRatherThanAddingToIt()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-branches", allBranches: false);
        List<int> branches = await BranchIdsAsync();

        await admin.PutAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/branches"),
            new { branchIds = new[] { branches[0], branches[1] }, hasAllBranches = false });

        await admin.PutAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/branches"),
            new { branchIds = new[] { branches[1] }, hasAllBranches = false });

        UserRow after = await FindUserAsync(admin, "ua-branches");

        // Replaced, not merged. Reach is a set, and an add-only endpoint would
        // make removing a branch impossible without a second verb.
        after.BranchIds.ShouldBe([branches[1]]);
    }

    [Fact]
    public async Task SetBranches_ToAllBranches_ClearsTheExplicitList()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-all-branches", allBranches: false);
        List<int> branches = await BranchIdsAsync();

        await admin.PutAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/branches"),
            new { branchIds = new[] { branches[0] }, hasAllBranches = false });

        await admin.PutAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/branches"),
            new { branchIds = Array.Empty<int>(), hasAllBranches = true });

        UserRow after = await FindUserAsync(admin, "ua-all-branches");

        after.HasAllBranches.ShouldBeTrue();
        after.BranchIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task SetOverride_DenyingACapability_RemovesItAtTheNextSignIn()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-deny");
        int branchAdminId = await RoleIdAsync(WellKnownRoles.BranchAdmin);

        await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/roles"), new { roleId = branchAdminId });

        await admin.PutAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/overrides"),
            new { capability = Capabilities.AllocationApprove, isGranted = false, reason = "Under review" });

        using HttpClient anonymous = factory.CreateAnonymousClient();

        SignInResponse? signIn = await (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-deny", password = TemporaryPassword }))
            .Content.ReadFromJsonAsync<SignInResponse>();

        // Deny beats the role, end to end through the token.
        signIn!.Capabilities.ShouldNotContain(Capabilities.AllocationApprove);
        signIn.Capabilities.ShouldContain(Capabilities.AssetView);
    }

    [Fact]
    public async Task ClearOverride_RestoresWhatTheRolesSay()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-clear-override");
        int branchAdminId = await RoleIdAsync(WellKnownRoles.BranchAdmin);

        await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/roles"), new { roleId = branchAdminId });

        await admin.PutAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/overrides"),
            new { capability = Capabilities.AllocationApprove, isGranted = false, reason = "Temporary" });

        await admin.DeleteAsync(
            Url($"/api/identity/users/{user.Id}/overrides/{Capabilities.AllocationApprove}"));

        using HttpClient anonymous = factory.CreateAnonymousClient();

        SignInResponse? signIn = await (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-clear-override", password = TemporaryPassword }))
            .Content.ReadFromJsonAsync<SignInResponse>();

        signIn!.Capabilities.ShouldContain(Capabilities.AllocationApprove);
    }

    [Fact]
    public async Task SetOverride_WithAnUnknownCapability_ReturnsBadRequest()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-bad-capability");

        using HttpResponseMessage response = await admin.PutAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/overrides"),
            new { capability = "not.a.capability", isGranted = true, reason = (string?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SetOverride_DenyingYourselfUserManagement_IsRefused()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        int adminId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Identity.Domain.User>()
                .Where(user => user.Username == "admin")
                .Select(user => user.Id)
                .FirstAsync());

        using HttpResponseMessage response = await admin.PutAsJsonAsync(
            Url($"/api/identity/users/{adminId}/overrides"),
            new { capability = Capabilities.UserManage, isGranted = false, reason = "Oops" });

        // Otherwise the last administrator can lock everyone out of user
        // administration with one request.
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Lock_StopsTheNextSignIn_AndUnlockRestoresIt()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-lockable");

        (await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/lock"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using HttpClient anonymous = factory.CreateAnonymousClient();

        (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-lockable", password = TemporaryPassword }))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        (await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/unlock"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-lockable", password = TemporaryPassword }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lock_Twice_ReturnsConflict()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-lock-twice");

        await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/lock"), new { });

        (await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/lock"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Lock_OnYourOwnAccount_IsRefused()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        int adminId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Identity.Domain.User>()
                .Where(user => user.Username == "admin")
                .Select(user => user.Id)
                .FirstAsync());

        (await admin.PostAsJsonAsync(Url($"/api/identity/users/{adminId}/lock"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ResetPassword_ReplacesThePasswordAndForcesAChange()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-reset");

        const string replacement = "a-brand-new-temporary-password";

        (await admin.PostAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/reset-password"),
            new { temporaryPassword = replacement }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using HttpClient anonymous = factory.CreateAnonymousClient();

        // The old one stops working and the new one is flagged for change.
        (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-reset", password = TemporaryPassword }))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        SignInResponse? signIn = await (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-reset", password = replacement }))
            .Content.ReadFromJsonAsync<SignInResponse>();

        signIn!.MustChangePassword.ShouldBeTrue();
    }

    [Fact]
    public async Task ResetPassword_AlsoUnlocksTheAccount()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        UserRow user = await CreateUserAsync(admin, "ua-reset-unlock");

        await admin.PostAsJsonAsync(Url($"/api/identity/users/{user.Id}/lock"), new { });

        const string replacement = "another-temporary-password";

        await admin.PostAsJsonAsync(
            Url($"/api/identity/users/{user.Id}/reset-password"),
            new { temporaryPassword = replacement });

        using HttpClient anonymous = factory.CreateAnonymousClient();

        // A reset that left the account locked would be a support call for
        // whoever asked for the reset.
        (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "ua-reset-unlock", password = replacement }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UserAdministration_WithoutTheCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "ua-branch-admin", [TestRoles.BranchAdmin], allBranches: true);

        (await client.GetAsync(Url("/api/identity/users"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await client.PostAsJsonAsync(Url("/api/identity/users"), NewUser("ua-sneaky")))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- helpers ----------

    private static object NewUser(string username, bool allBranches = true) => new
    {
        username,
        displayName = username,
        temporaryPassword = TemporaryPassword,
        employeeId = (int?)null,
        hasAllBranches = allBranches,
    };

    private static async Task<UserRow> CreateUserAsync(HttpClient client, string username, bool allBranches = true)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/users"), NewUser(username, allBranches));

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<UserRow>())!;
    }

    private static async Task<UserRow> FindUserAsync(HttpClient client, string username)
    {
        IReadOnlyCollection<UserRow>? users = await (await client.GetAsync(Url("/api/identity/users")))
            .Content.ReadFromJsonAsync<IReadOnlyCollection<UserRow>>();

        return users!.First(user => user.Username == username);
    }

    private async Task<int> RoleIdAsync(string roleName) =>
        await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Identity.Domain.Role>()
                .Where(role => role.RoleName == roleName)
                .Select(role => role.Id)
                .FirstAsync());

    private async Task<List<int>> BranchIdsAsync() =>
        await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                .OrderBy(location => location.Id)
                .Select(location => location.Id)
                .Take(2)
                .ToListAsync());

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
