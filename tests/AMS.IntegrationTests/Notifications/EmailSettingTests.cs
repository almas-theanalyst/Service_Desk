using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Notifications.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Notifications;

/// <summary>
/// Configuring where mail goes out from.
/// </summary>
/// <remarks>
/// These endpoints exist because the outbox drains into nothing without them:
/// the sender reads the default profile, and a system with no way to create one
/// queues messages that can never be sent. The tests that matter most here are
/// the ones about the password — it goes in, it is never returned, and an edit
/// that omits it does not blank it.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class EmailSettingTests(AmsApiFactory factory)
{
    private sealed record ProfileRow(
        int Id,
        string ProfileName,
        string Host,
        int Port,
        bool UseSsl,
        string FromAddress,
        string? Username,
        bool HasPassword,
        bool IsDefault,
        bool IsActive);

    [Fact]
    public async Task Create_StoresThePasswordEncryptedAndNeverReturnsIt()
    {
        using HttpClient admin = await SignInAsync("email-create");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Primary", password: "the-smtp-password"));

        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        ProfileRow? row = await created.Content.ReadFromJsonAsync<ProfileRow>();

        row.ShouldNotBeNull();
        row.HasPassword.ShouldBeTrue();

        string body = await created.Content.ReadAsStringAsync();

        // The whole point of write-only. A password that comes back in a
        // response is a password in every browser cache and proxy log.
        body.ShouldNotContain("the-smtp-password");

        await factory.WithDbAsync(async db =>
        {
            EmailSetting stored = await db.Set<EmailSetting>()
                .AsNoTracking()
                .FirstAsync(setting => setting.Id == row.Id);

            stored.SmtpPasswordEncrypted.ShouldNotBeNull();

            // Encrypted at rest, so a database backup does not carry the
            // credential in the clear.
            System.Text.Encoding.UTF8.GetString(stored.SmtpPasswordEncrypted)
                .ShouldNotContain("the-smtp-password");

            return true;
        });
    }

    [Fact]
    public async Task Create_MakesTheFirstProfileTheDefault()
    {
        // Whichever test runs first creates the only profile; later ones must
        // not steal the default from it.
        using HttpClient admin = await SignInAsync("email-first-default");

        bool anyBefore = await factory.WithDbAsync(async db => await db.Set<EmailSetting>().AnyAsync());

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture First"));

        ProfileRow? row = await created.Content.ReadFromJsonAsync<ProfileRow>();

        row.ShouldNotBeNull();

        // Requiring a second call to make the only profile usable is a step
        // everybody forgets, and the symptom is email silently not sending.
        row.IsDefault.ShouldBe(!anyBefore);
    }

    [Fact]
    public async Task Update_WithoutAPassword_KeepsTheStoredOne()
    {
        using HttpClient admin = await SignInAsync("email-keep-password");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Keep", password: "original-password"));

        ProfileRow? row = await created.Content.ReadFromJsonAsync<ProfileRow>();

        row.ShouldNotBeNull();

        byte[]? before = await ReadPasswordAsync(row.Id);

        using HttpResponseMessage updated = await admin.PutAsJsonAsync(
            Url($"/api/settings/email/{row.Id}"),
            NewProfile("Fixture Keep", password: null, port: 2525));

        updated.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        byte[]? after = await ReadPasswordAsync(row.Id);

        // A form that posts the whole object would otherwise blank the password
        // every time somebody corrected the port number.
        after.ShouldNotBeNull();
        after.ShouldBe(before);
    }

    [Fact]
    public async Task Update_WithAnEmptyPassword_ClearsIt()
    {
        using HttpClient admin = await SignInAsync("email-clear-password");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Clear", password: "to-be-removed"));

        ProfileRow? row = await created.Content.ReadFromJsonAsync<ProfileRow>();

        row.ShouldNotBeNull();

        using HttpResponseMessage updated = await admin.PutAsJsonAsync(
            Url($"/api/settings/email/{row.Id}"),
            NewProfile("Fixture Clear", password: string.Empty));

        updated.EnsureSuccessStatusCode();

        // Needed for a relay that authenticates by IP, where a leftover
        // password fails the send.
        (await ReadPasswordAsync(row.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task SetDefault_MovesItAndLeavesExactlyOne()
    {
        using HttpClient admin = await SignInAsync("email-default");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Second"));

        ProfileRow? row = await created.Content.ReadFromJsonAsync<ProfileRow>();

        row.ShouldNotBeNull();

        using HttpResponseMessage promoted = await admin.PostAsJsonAsync(
            Url($"/api/settings/email/{row.Id}/default"),
            new { });

        promoted.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        int defaults = await factory.WithDbAsync(async db =>
            await db.Set<EmailSetting>().CountAsync(setting => setting.IsDefault));

        // A filtered unique index enforces this, so the clear and the set have
        // to happen in one transaction — two rows claiming it would be rejected
        // half way through.
        defaults.ShouldBe(1);

        bool isNowDefault = await factory.WithDbAsync(async db => await db.Set<EmailSetting>()
            .AnyAsync(setting => setting.Id == row.Id && setting.IsDefault));

        isNowDefault.ShouldBeTrue();
    }

    [Fact]
    public async Task SetDefault_OnAnInactiveProfile_ReturnsConflict()
    {
        using HttpClient admin = await SignInAsync("email-inactive-default");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Inactive", isActive: false));

        ProfileRow? row = await created.Content.ReadFromJsonAsync<ProfileRow>();

        row.ShouldNotBeNull();

        using HttpResponseMessage promoted = await admin.PostAsJsonAsync(
            Url($"/api/settings/email/{row.Id}/default"),
            new { });

        // Making an inactive profile the default means nothing sends, silently.
        promoted.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SendTest_QueuesThroughTheOutboxRatherThanSendingInline()
    {
        using HttpClient admin = await SignInAsync("email-test-send");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Test Send"));

        ProfileRow? row = await created.Content.ReadFromJsonAsync<ProfileRow>();

        row.ShouldNotBeNull();

        using HttpResponseMessage promoted = await admin.PostAsJsonAsync(
            Url($"/api/settings/email/{row.Id}/default"),
            new { });

        promoted.EnsureSuccessStatusCode();

        using HttpResponseMessage sent = await admin.PostAsJsonAsync(
            Url($"/api/settings/email/{row.Id}/test"),
            new { toAddress = "test.target@example.com" });

        // Accepted, not OK: reporting success before the drain has run would
        // call a broken mail server a working one.
        sent.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        bool queued = await factory.WithDbAsync(async db => await db.Set<EmailOutbox>()
            .AnyAsync(email => email.ToAddress == "test.target@example.com"
                            && email.Status == EmailStatus.Pending));

        // Through the outbox, so the test exercises the path real mail takes.
        // A test that connected directly would pass while every actual
        // notification sat unsent.
        queued.ShouldBeTrue();
    }

    [Fact]
    public async Task SendTest_OnANonDefaultProfile_ReturnsConflict()
    {
        using HttpClient admin = await SignInAsync("email-test-nondefault");

        using HttpResponseMessage first = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Non Default A"));

        ProfileRow? rowA = await first.Content.ReadFromJsonAsync<ProfileRow>();

        using HttpResponseMessage second = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Non Default B"));

        ProfileRow? rowB = await second.Content.ReadFromJsonAsync<ProfileRow>();

        rowA.ShouldNotBeNull();
        rowB.ShouldNotBeNull();

        using HttpResponseMessage promoted = await admin.PostAsJsonAsync(
            Url($"/api/settings/email/{rowA.Id}/default"),
            new { });

        promoted.EnsureSuccessStatusCode();

        using HttpResponseMessage sent = await admin.PostAsJsonAsync(
            Url($"/api/settings/email/{rowB.Id}/test"),
            new { toAddress = "wrong.profile@example.com" });

        // Testing a profile nothing sends through reports on a configuration
        // that is not the one in use.
        sent.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("", "smtp.example.com", 587, "from@example.com")]
    [InlineData("Fixture Bad", "", 587, "from@example.com")]
    [InlineData("Fixture Bad", "smtp.example.com", 0, "from@example.com")]
    [InlineData("Fixture Bad", "smtp.example.com", 70000, "from@example.com")]
    [InlineData("Fixture Bad", "smtp.example.com", 587, "")]
    public async Task Create_WithInvalidInput_ReturnsBadRequest(
        string name,
        string host,
        int port,
        string fromAddress)
    {
        using HttpClient admin = await SignInAsync("email-invalid");

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            new
            {
                profileName = name,
                host,
                port,
                useSsl = true,
                fromAddress,
                username = (string?)null,
                password = (string?)null,
                isActive = true,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithADuplicateName_ReturnsConflict()
    {
        using HttpClient admin = await SignInAsync("email-duplicate");

        using HttpResponseMessage first = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Duplicate Profile"));

        first.EnsureSuccessStatusCode();

        using HttpResponseMessage second = await admin.PostAsJsonAsync(
            Url("/api/settings/email"),
            NewProfile("Fixture Duplicate Profile"));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Settings_WithoutSettingsManage_AreForbidden()
    {
        using HttpClient viewer = await SignInAsync(
            "email-viewer",
            denied: [AMS.Api.Common.Auth.Capabilities.SettingsManage]);

        using HttpResponseMessage response = await viewer.GetAsync(Url("/api/settings/email"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private Task<HttpClient> SignInAsync(string username, IReadOnlyCollection<string>? denied = null) =>
        TestUsers.CreateAndSignInAsync(
            factory,
            username,
            [TestRoles.SuperAdmin],
            allBranches: true,
            denied: denied);

    private Task<byte[]?> ReadPasswordAsync(int profileId) =>
        factory.WithDbAsync(async db => await db.Set<EmailSetting>()
            .AsNoTracking()
            .Where(setting => setting.Id == profileId)
            .Select(setting => setting.SmtpPasswordEncrypted)
            .FirstAsync());

    private static object NewProfile(
        string name,
        string? password = "fixture-password",
        int port = 587,
        bool isActive = true) => new
        {
            profileName = name,
            host = "smtp.example.com",
            port,
            useSsl = true,
            fromAddress = "ams@example.com",
            username = "ams-mailer",
            password,
            isActive,
        };

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
