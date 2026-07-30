using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AMS.Api.Modules.Identity.Data;

/// <summary>
/// RFC 6238 time-based one-time passwords — the six-digit codes an authenticator
/// app shows.
/// </summary>
/// <remarks>
/// Implemented here rather than taken from a package: it is forty lines of
/// HMAC over a counter, and the alternative is a dependency in the
/// authentication path that has to be audited on every upgrade.
/// <para>
/// The verification window is one step either side. Zero rejects a code typed
/// as the clock rolls over, which users read as "the app is broken"; anything
/// wider extends every code's life for no benefit.
/// </para>
/// </remarks>
internal sealed class TotpService
{
    /// <summary>Seconds each code is valid for. Thirty is what every authenticator app assumes.</summary>
    private const int StepSeconds = 30;

    /// <summary>Steps accepted either side of the current one, to absorb clock drift.</summary>
    private const int DriftSteps = 1;

    private const int Digits = 6;

    /// <summary>Generates a new 160-bit secret, Base32-encoded for the authenticator app.</summary>
    public static string GenerateSecret()
    {
        byte[] secret = RandomNumberGenerator.GetBytes(20);

        return Base32.Encode(secret);
    }

    /// <summary>
    /// Builds the <c>otpauth://</c> URI the enrollment QR code encodes.
    /// </summary>
    public static string BuildProvisioningUri(string secret, string username, string issuer)
    {
        string label = Uri.EscapeDataString($"{issuer}:{username}");
        string escapedIssuer = Uri.EscapeDataString(issuer);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"otpauth://totp/{label}?secret={secret}&issuer={escapedIssuer}&algorithm=SHA1&digits={Digits}&period={StepSeconds}");
    }

    /// <summary>Whether <paramref name="code"/> is valid for <paramref name="secret"/> at <paramref name="utcNow"/>.</summary>
    public static bool Verify(string secret, string code, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != Digits)
        {
            return false;
        }

        byte[] key = Base32.Decode(secret);
        long step = ToUnixSeconds(utcNow) / StepSeconds;

        for (long candidate = step - DriftSteps; candidate <= step + DriftSteps; candidate++)
        {
            // Fixed-time comparison: a code check that returns faster for a
            // wrong first digit leaks the code one digit at a time.
            if (CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(Compute(key, candidate)),
                    Encoding.ASCII.GetBytes(code)))
            {
                return true;
            }
        }

        return false;
    }

    // CA5350: HMAC-SHA1 is the default RFC 6238 specifies, and it is what every
    // authenticator app implements — Google Authenticator, Microsoft
    // Authenticator and Authy all ignore the algorithm parameter in the
    // provisioning URI and assume SHA-1. Choosing SHA-256 here would produce
    // codes no user's app can generate. The known SHA-1 weakness is collision
    // resistance, which a 30-second HMAC over a counter does not rely on.
#pragma warning disable CA5350
    private static string Compute(byte[] key, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(key, counter, hash);

        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24)
                     | ((hash[offset + 1] & 0xFF) << 16)
                     | ((hash[offset + 2] & 0xFF) << 8)
                     | (hash[offset + 3] & 0xFF);

        return (binary % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }
#pragma warning restore CA5350

    private static long ToUnixSeconds(DateTime utcNow) =>
        (long)(utcNow - DateTime.UnixEpoch).TotalSeconds;
}

/// <summary>Base32 (RFC 4648, no padding) — the encoding authenticator apps expect for the shared secret.</summary>
internal static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(ReadOnlySpan<byte> data)
    {
        StringBuilder builder = new((data.Length * 8 / 5) + 1);
        int buffer = 0;
        int bitsLeft = 0;

        foreach (byte value in data)
        {
            buffer = (buffer << 8) | value;
            bitsLeft += 8;

            while (bitsLeft >= 5)
            {
                builder.Append(Alphabet[(buffer >> (bitsLeft - 5)) & 31]);
                bitsLeft -= 5;
            }
        }

        if (bitsLeft > 0)
        {
            builder.Append(Alphabet[(buffer << (5 - bitsLeft)) & 31]);
        }

        return builder.ToString();
    }

    public static byte[] Decode(string encoded)
    {
        ArgumentNullException.ThrowIfNull(encoded);

        List<byte> bytes = new(encoded.Length * 5 / 8);
        int buffer = 0;
        int bitsLeft = 0;

        foreach (char character in encoded.ToUpperInvariant())
        {
            int index = Alphabet.IndexOf(character, StringComparison.Ordinal);

            if (index < 0)
            {
                continue;
            }

            buffer = (buffer << 5) | index;
            bitsLeft += 5;

            if (bitsLeft >= 8)
            {
                bytes.Add((byte)((buffer >> (bitsLeft - 8)) & 0xFF));
                bitsLeft -= 8;
            }
        }

        return [.. bytes];
    }
}
