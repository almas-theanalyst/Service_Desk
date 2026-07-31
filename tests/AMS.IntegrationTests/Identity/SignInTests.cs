using System.Net;
using System.Net.Http.Json;
using AMS.Api.Common.Auth;
using AMS.IntegrationTests.Infrastructure;
using Shouldly;

namespace AMS.IntegrationTests.Identity;

/// <summary>Sign-in, and everything about it that should refuse.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class SignInTests(AmsApiFactory factory)
{
    private sealed record SignInResponse(
        string Token,
        DateTime ExpiresOnUtc,
        string DisplayName,
        IReadOnlyCollection<string> Roles,
        IReadOnlyCollection<string> Capabilities,
        IReadOnlyCollection<int> BranchIds,
        bool HasAllBranches,
        bool MustChangePassword,
        bool MfaRequired,
        string? ChallengeToken);

    [Fact]
    public async Task SignIn_WithValidCredentials_ReturnsTokenAndResolvedCapabilities()
    {
        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "admin", password = "development-only" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        SignInResponse? payload = await response.Content.ReadFromJsonAsync<SignInResponse>();

        payload.ShouldNotBeNull();
        payload.Token.ShouldNotBeNullOrWhiteSpace();
        payload.Roles.ShouldContain(WellKnownRoles.SuperAdmin);
        payload.HasAllBranches.ShouldBeTrue();
        payload.MfaRequired.ShouldBeFalse();

        // The capability set is resolved server-side from the roles, not sent by
        // the client — this asserts the resolution actually ran.
        payload.Capabilities.ShouldContain(Capabilities.AssetView);
        payload.Capabilities.ShouldContain(Capabilities.UserManage);
    }

    [Fact]
    public async Task SignIn_WithWrongPassword_ReturnsUnauthorized()
    {
        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "admin", password = "not-the-password" });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SignIn_WithUnknownUser_ReturnsUnauthorizedIndistinguishableFromWrongPassword()
    {
        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage unknown = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "nobody-by-that-name", password = "whatever" });

        using HttpResponseMessage wrongPassword = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "admin", password = "still-not-it" });

        // Deliberately identical. A different status or message for an unknown
        // user turns the sign-in endpoint into a way to enumerate accounts.
        unknown.StatusCode.ShouldBe(wrongPassword.StatusCode);

        // Compare the human-facing detail, not the whole body: problem details
        // carry a per-request traceId, which differs by design.
        string unknownDetail = await DetailOf(unknown);
        string wrongDetail = await DetailOf(wrongPassword);

        unknownDetail.ShouldBe(wrongDetail);
    }

    [Fact]
    public async Task SignIn_ForInactiveUser_IsRefused()
    {
        await TestUsers.CreateAsync(factory, "signin-inactive", [TestRoles.Employee]);

        await factory.WithDbAsync(async db =>
        {
            AMS.Api.Modules.Identity.Domain.User user = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .FirstAsync(db.Set<AMS.Api.Modules.Identity.Domain.User>(), candidate => candidate.Username == "signin-inactive");

            user.IsActive = false;

            return await db.SaveChangesAsync();
        });

        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "signin-inactive", password = TestUsers.Password });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SignIn_ForLockedAccount_IsRefusedEvenWithTheCorrectPassword()
    {
        await TestUsers.CreateAsync(factory, "signin-locked", [TestRoles.Employee]);

        await factory.WithDbAsync(async db =>
        {
            AMS.Api.Modules.Identity.Domain.User user = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .FirstAsync(db.Set<AMS.Api.Modules.Identity.Domain.User>(), candidate => candidate.Username == "signin-locked");

            user.IsLocked = true;

            return await db.SaveChangesAsync();
        });

        using HttpClient client = factory.CreateAnonymousClient();

        // The correct password. A locked account that still answers "yes, that
        // was the right password" is a password oracle.
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "signin-locked", password = TestUsers.Password });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SignIn_ResolvesTheUnionOfSeveralRoles()
    {
        using HttpClient _ = await TestUsers.CreateAndSignInAsync(
            factory,
            "signin-multi-role",
            [TestRoles.Technician, TestRoles.BranchAdmin]);

        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "signin-multi-role", password = TestUsers.Password });

        SignInResponse? payload = await response.Content.ReadFromJsonAsync<SignInResponse>();

        payload.ShouldNotBeNull();
        payload.Roles.Count.ShouldBe(2);

        // From BranchAdmin only, and from Technician only. The union is the
        // whole reason a user may hold more than one role.
        payload.Capabilities.ShouldContain(Capabilities.AllocationApprove);
        payload.Capabilities.ShouldContain(Capabilities.VerificationRecord);
    }

    [Fact]
    public async Task SignIn_AppliesAPerUserDenyOverTheRoleGrant()
    {
        await TestUsers.CreateAsync(
            factory,
            "signin-denied",
            [TestRoles.BranchAdmin],
            denied: [Capabilities.AllocationApprove]);

        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "signin-denied", password = TestUsers.Password });

        SignInResponse? payload = await response.Content.ReadFromJsonAsync<SignInResponse>();

        payload.ShouldNotBeNull();
        payload.Capabilities.ShouldNotContain(Capabilities.AllocationApprove);

        // Everything else the role grants survives — the deny is surgical.
        payload.Capabilities.ShouldContain(Capabilities.AssetView);
    }

    [Fact]
    public async Task SignIn_AppliesAPerUserGrantTheRolesDoNotProvide()
    {
        await TestUsers.CreateAsync(
            factory,
            "signin-granted",
            [TestRoles.Employee],
            granted: [Capabilities.ContractManage]);

        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "signin-granted", password = TestUsers.Password });

        SignInResponse? payload = await response.Content.ReadFromJsonAsync<SignInResponse>();

        payload.ShouldNotBeNull();
        payload.Capabilities.ShouldContain(Capabilities.ContractManage);
    }

    [Fact]
    public async Task SignIn_CarriesTheUsersBranchesWhenTheyAreNotScopedToAll()
    {
        int branchId = await factory.WithDbAsync(async db =>
            await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync(
                Queryable.Select(db.Set<AMS.Api.Modules.Organization.Domain.Location>(), location => location.Id)));

        await TestUsers.CreateAsync(factory, "signin-scoped", [TestRoles.BranchAdmin], branchIds: [branchId]);

        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "signin-scoped", password = TestUsers.Password });

        SignInResponse? payload = await response.Content.ReadFromJsonAsync<SignInResponse>();

        payload.ShouldNotBeNull();
        payload.HasAllBranches.ShouldBeFalse();
        payload.BranchIds.ShouldBe([branchId]);
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);

    /// <summary>Reads the problem-details <c>detail</c>, ignoring the per-request trace id.</summary>
    private static async Task<string> DetailOf(HttpResponseMessage response)
    {
        using var document = System.Text.Json.JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        return document.RootElement.GetProperty("detail").GetString() ?? string.Empty;
    }
}
