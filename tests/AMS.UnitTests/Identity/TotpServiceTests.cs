using System.Globalization;
using AMS.Api.Modules.Identity.Data;
using Shouldly;

namespace AMS.UnitTests.Identity;

/// <summary>
/// The second factor. Both halves matter: a code that should work and does not
/// is a lockout, and a code that should not work and does is the whole factor
/// gone.
/// </summary>
public sealed class TotpServiceTests
{
    /// <summary>A fixed instant, so nothing here depends on when it runs.</summary>
    private static readonly DateTime Now = new(2026, 7, 31, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void GenerateSecret_ProducesDecodableBase32()
    {
        string secret = TotpService.GenerateSecret();

        secret.ShouldNotBeNullOrWhiteSpace();
        secret.ShouldAllBe(character => "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".Contains(character, StringComparison.Ordinal));
    }

    [Fact]
    public void GenerateSecret_ProducesADifferentSecretEachTime()
    {
        // A generator that repeats would hand two users the same second factor.
        HashSet<string> secrets = [.. Enumerable.Range(0, 50).Select(_ => TotpService.GenerateSecret())];

        secrets.Count.ShouldBe(50);
    }

    [Fact]
    public void Verify_WithTheCurrentCode_Succeeds()
    {
        string secret = TotpService.GenerateSecret();
        string code = CodeFor(secret, Now);

        TotpService.Verify(secret, code, Now).ShouldBeTrue();
    }

    [Fact]
    public void Verify_WithTheCodeFromThePreviousStep_Succeeds()
    {
        // One step of drift either side is deliberate. Rejecting a code typed as
        // the clock rolls over reads to users as "the app is broken", and they
        // are not wrong to think so.
        string secret = TotpService.GenerateSecret();
        string code = CodeFor(secret, Now.AddSeconds(-30));

        TotpService.Verify(secret, code, Now).ShouldBeTrue();
    }

    [Fact]
    public void Verify_WithTheCodeFromTheNextStep_Succeeds()
    {
        string secret = TotpService.GenerateSecret();
        string code = CodeFor(secret, Now.AddSeconds(30));

        TotpService.Verify(secret, code, Now).ShouldBeTrue();
    }

    [Fact]
    public void Verify_WithACodeTwoStepsOld_Fails()
    {
        // The other edge of the window. Widening it extends every code's life
        // for no benefit, so this test is what stops the window creeping.
        string secret = TotpService.GenerateSecret();
        string code = CodeFor(secret, Now.AddSeconds(-90));

        TotpService.Verify(secret, code, Now).ShouldBeFalse();
    }

    [Fact]
    public void Verify_WithACodeFromAnotherSecret_Fails()
    {
        string mine = TotpService.GenerateSecret();
        string theirs = TotpService.GenerateSecret();

        TotpService.Verify(mine, CodeFor(theirs, Now), Now).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("     ")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("abcdef")]
    public void Verify_WithMalformedInput_FailsWithoutThrowing(string code)
    {
        // These arrive from a phone keypad and a paste buffer. None may throw —
        // an exception here is a 500 on the sign-in path.
        string secret = TotpService.GenerateSecret();

        TotpService.Verify(secret, code, Now).ShouldBeFalse();
    }

    [Fact]
    public void BuildProvisioningUri_CarriesTheParametersAuthenticatorAppsExpect()
    {
        string secret = TotpService.GenerateSecret();

        string uri = TotpService.BuildProvisioningUri(secret, "arun.prakash", "AssetTrack");

        uri.ShouldStartWith("otpauth://totp/");
        uri.ShouldContain($"secret={secret}");
        uri.ShouldContain("issuer=AssetTrack");
        uri.ShouldContain("digits=6");
        uri.ShouldContain("period=30");
    }

    [Fact]
    public void BuildProvisioningUri_EscapesAnIssuerContainingASpace()
    {
        // The brand name is configurable and will eventually contain a space.
        // Unescaped, it truncates the label and the app shows the wrong account.
        string uri = TotpService.BuildProvisioningUri(TotpService.GenerateSecret(), "meera.iyer", "Asset Track");

        uri.ShouldContain("Asset%20Track");
        uri.ShouldNotContain("Asset Track");
    }

    [Fact]
    public void Base32_RoundTripsArbitraryBytes()
    {
        byte[] original = [0x00, 0x01, 0x7F, 0x80, 0xFF, 0xAB, 0xCD];

        byte[] roundTripped = Base32.Decode(Base32.Encode(original));

        roundTripped.ShouldBe(original);
    }

    /// <summary>
    /// Computes the code the way an authenticator app would, so the tests verify
    /// against an independent derivation rather than against the code under test.
    /// </summary>
    private static string CodeFor(string secret, DateTime instant)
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
}
