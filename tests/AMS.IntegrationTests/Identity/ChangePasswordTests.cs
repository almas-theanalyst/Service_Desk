using System.Net;
using System.Net.Http.Json;
using AMS.IntegrationTests.Infrastructure;
using Shouldly;

namespace AMS.IntegrationTests.Identity;

/// <summary>Changing one's own password — the exit from a forced reset.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class ChangePasswordTests(AmsApiFactory factory)
{
    private const string NewPassword = "a-perfectly-long-new-password";

    [Fact]
    public async Task ChangePassword_WithTheCorrectCurrentPassword_Succeeds()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "pwd-happy", [TestRoles.Employee], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/change-password"),
            new { currentPassword = TestUsers.Password, newPassword = NewPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The new password works and the old one does not — the change actually
        // took, rather than merely returning 204.
        using HttpClient anonymous = factory.CreateAnonymousClient();

        (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "pwd-happy", password = NewPassword }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        (await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "pwd-happy", password = TestUsers.Password }))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangePassword_ClearsTheMustChangeFlag()
    {
        await TestUsers.CreateAsync(factory, "pwd-forced", [TestRoles.Employee], allBranches: true);

        await factory.WithDbAsync(async db =>
        {
            AMS.Api.Modules.Identity.Domain.User user = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .FirstAsync(db.Set<AMS.Api.Modules.Identity.Domain.User>(), row => row.Username == "pwd-forced");

            user.MustChangePassword = true;

            return await db.SaveChangesAsync();
        });

        using HttpClient client = await factory.CreateClientAsync("pwd-forced", TestUsers.Password);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/change-password"),
            new { currentPassword = TestUsers.Password, newPassword = NewPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The flag was the whole reason this endpoint had to exist. An account
        // told to change its password by a system with no way to do it is
        // locked out by design.
        bool mustStillChange = await factory.WithDbAsync(async db =>
            await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync(
                Queryable.Select(
                    Queryable.Where(
                        db.Set<AMS.Api.Modules.Identity.Domain.User>(),
                        row => row.Username == "pwd-forced"),
                    row => row.MustChangePassword)));

        mustStillChange.ShouldBeFalse();
    }

    [Fact]
    public async Task ChangePassword_WithTheWrongCurrentPassword_ReturnsBadRequest()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "pwd-wrong-current", [TestRoles.Employee], allBranches: true);

        // Authenticated, but the current password still has to be proven. A
        // token left open on an unattended machine must not be enough to take
        // the account permanently.
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/change-password"),
            new { currentPassword = "not-the-current-one", newPassword = NewPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangePassword_WithoutAuthentication_ReturnsUnauthorized()
    {
        using HttpClient anonymous = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await anonymous.PostAsJsonAsync(
            Url("/api/identity/change-password"),
            new { currentPassword = "anything", newPassword = NewPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("")]
    [InlineData("            ")]
    public async Task ChangePassword_WithATooShortNewPassword_ReturnsBadRequest(string candidate)
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, $"pwd-short-{candidate.Length}", [TestRoles.Employee], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/change-password"),
            new { currentPassword = TestUsers.Password, newPassword = candidate });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangePassword_ToTheSamePassword_ReturnsBadRequest()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "pwd-same", [TestRoles.Employee], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/change-password"),
            new { currentPassword = TestUsers.Password, newPassword = TestUsers.Password });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
