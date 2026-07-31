using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AMS.Api.Modules.Identity.Data;
using AMS.IntegrationTests.Infrastructure;
using Shouldly;

namespace AMS.IntegrationTests.Identity;

/// <summary>
/// The second factor, end to end: enroll, confirm, challenge, verify, recover.
/// </summary>
/// <remarks>
/// Codes are computed here from the returned secret using the same RFC the
/// authenticator app implements, so these tests exercise the real verification
/// path rather than a stubbed one.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class MfaTests(AmsApiFactory factory)
{
    private sealed record EnrollmentResponse(string Secret, string ProvisioningUri);

    private sealed record RecoveryCodesResponse(IReadOnlyCollection<string> Codes);

    private sealed record SignInResponse(string Token, bool MfaRequired, string? ChallengeToken);

    [Fact]
    public async Task Enroll_ReturnsASecretAndAScannableUri_ButDoesNotEnableMfaYet()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "mfa-enroll-only", [TestRoles.Employee], allBranches: true);

        EnrollmentResponse enrollment = await EnrollAsync(client);

        enrollment.Secret.ShouldNotBeNullOrWhiteSpace();
        enrollment.ProvisioningUri.ShouldStartWith("otpauth://totp/");

        // Not enabled until confirmed. Enabling on generation locks out everyone
        // whose scan silently failed, which is the one mistake enrollment must
        // not make.
        using HttpClient anonymous = factory.CreateAnonymousClient();

        using HttpResponseMessage signIn = await anonymous.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username = "mfa-enroll-only", password = TestUsers.Password });

        SignInResponse? payload = await signIn.Content.ReadFromJsonAsync<SignInResponse>();

        payload.ShouldNotBeNull();
        payload.MfaRequired.ShouldBeFalse();
    }

    [Fact]
    public async Task Confirm_WithAWrongCode_ReturnsBadRequest()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "mfa-wrong-code", [TestRoles.Employee], allBranches: true);

        await EnrollAsync(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/mfa/confirm"),
            new { code = "000000" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task FullFlow_EnrollConfirmChallengeVerify_IssuesAnAccessToken()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "mfa-full-flow", [TestRoles.Employee], allBranches: true);

        EnrollmentResponse enrollment = await EnrollAsync(client);

        RecoveryCodesResponse codes = await ConfirmAsync(client, enrollment.Secret);

        codes.Codes.Count.ShouldBe(10);

        // Signing in now yields a challenge, not a token.
        using HttpClient anonymous = factory.CreateAnonymousClient();

        SignInResponse challenge = await SignInAsync(anonymous, "mfa-full-flow");

        challenge.MfaRequired.ShouldBeTrue();
        challenge.Token.ShouldBeEmpty();
        challenge.ChallengeToken.ShouldNotBeNullOrWhiteSpace();

        // Exchange the challenge plus a live code for the real token.
        using HttpResponseMessage verify = await anonymous.PostAsJsonAsync(
            Url("/api/identity/mfa/verify"),
            new { challengeToken = challenge.ChallengeToken, code = CodeAt(enrollment.Secret, factory.UtcNow) });

        verify.StatusCode.ShouldBe(HttpStatusCode.OK);

        SignInResponse? verified = await verify.Content.ReadFromJsonAsync<SignInResponse>();

        verified.ShouldNotBeNull();
        verified.Token.ShouldNotBeNullOrWhiteSpace();
        verified.MfaRequired.ShouldBeFalse();
    }

    [Fact]
    public async Task Verify_WithAWrongCode_ReturnsUnauthorized()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "mfa-bad-verify", [TestRoles.Employee], allBranches: true);

        EnrollmentResponse enrollment = await EnrollAsync(client);
        await ConfirmAsync(client, enrollment.Secret);

        using HttpClient anonymous = factory.CreateAnonymousClient();
        SignInResponse challenge = await SignInAsync(anonymous, "mfa-bad-verify");

        using HttpResponseMessage verify = await anonymous.PostAsJsonAsync(
            Url("/api/identity/mfa/verify"),
            new { challengeToken = challenge.ChallengeToken, code = "111111" });

        verify.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Verify_WithAGarbageChallenge_ReturnsUnauthorized()
    {
        using HttpClient anonymous = factory.CreateAnonymousClient();

        using HttpResponseMessage verify = await anonymous.PostAsJsonAsync(
            Url("/api/identity/mfa/verify"),
            new { challengeToken = "not.a.challenge", code = "123456" });

        verify.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChallengeToken_IsNotAcceptedAsAnAccessTokenElsewhere()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "mfa-challenge-scope", [TestRoles.Technician], allBranches: true);

        EnrollmentResponse enrollment = await EnrollAsync(client);
        await ConfirmAsync(client, enrollment.Secret);

        using HttpClient anonymous = factory.CreateAnonymousClient();
        SignInResponse challenge = await SignInAsync(anonymous, "mfa-challenge-scope");

        using HttpClient impostor = factory.CreateAnonymousClient();
        impostor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", challenge.ChallengeToken);

        using HttpResponseMessage response = await impostor.GetAsync(Url("/api/assets"));

        // The whole reason the challenge carries its own audience. If it were
        // merely an access token with a flag, this request would succeed and the
        // second factor would be decorative.
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RecoveryCode_WorksOnce_AndIsRefusedTheSecondTime()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "mfa-recovery", [TestRoles.Employee], allBranches: true);

        EnrollmentResponse enrollment = await EnrollAsync(client);
        RecoveryCodesResponse codes = await ConfirmAsync(client, enrollment.Secret);

        string recoveryCode = codes.Codes.First();

        using HttpClient anonymous = factory.CreateAnonymousClient();

        SignInResponse first = await SignInAsync(anonymous, "mfa-recovery");

        using HttpResponseMessage accepted = await anonymous.PostAsJsonAsync(
            Url("/api/identity/mfa/verify"),
            new { challengeToken = first.ChallengeToken, code = recoveryCode });

        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Single use. A recovery code bypasses the second factor, so one that
        // keeps working is a permanent bypass sitting in someone's drawer.
        SignInResponse second = await SignInAsync(anonymous, "mfa-recovery");

        using HttpResponseMessage reused = await anonymous.PostAsJsonAsync(
            Url("/api/identity/mfa/verify"),
            new { challengeToken = second.ChallengeToken, code = recoveryCode });

        reused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Enroll_WithoutAuthentication_IsRefused()
    {
        using HttpClient anonymous = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await anonymous.PostAsJsonAsync(
            Url("/api/identity/mfa/enroll"),
            new { });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task<EnrollmentResponse> EnrollAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/mfa/enroll"),
            new { });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<EnrollmentResponse>())!;
    }

    private async Task<RecoveryCodesResponse> ConfirmAsync(HttpClient client, string secret)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/mfa/confirm"),
            new { code = CodeAt(secret, factory.UtcNow) });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<RecoveryCodesResponse>())!;
    }

    private static async Task<SignInResponse> SignInAsync(HttpClient client, string username)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/identity/login"),
            new { username, password = TestUsers.Password });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<SignInResponse>())!;
    }

    /// <summary>
    /// The code an authenticator app would be showing right now.
    /// </summary>
    /// <remarks>
    /// Derived independently of the service under test, from the secret the API
    /// handed out — so a change that broke code generation would fail here
    /// rather than agreeing with itself.
    /// </remarks>
    private static string CodeAt(string secret, DateTime instant)
    {
        byte[] key = Base32.Decode(secret);
        long step = (long)(instant - DateTime.UnixEpoch).TotalSeconds / 30;

        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);

#pragma warning disable CA5350 // RFC 6238 specifies HMAC-SHA1; see TotpService.
        Span<byte> hash = stackalloc byte[System.Security.Cryptography.HMACSHA1.HashSizeInBytes];
        System.Security.Cryptography.HMACSHA1.HashData(key, counter, hash);
#pragma warning restore CA5350

        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24)
                     | ((hash[offset + 1] & 0xFF) << 16)
                     | ((hash[offset + 2] & 0xFF) << 8)
                     | (hash[offset + 3] & 0xFF);

        return (binary % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
