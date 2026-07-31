using System.Security.Cryptography;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Discovery.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Discovery.Data;

/// <summary>A newly issued key. The plaintext exists only in the response that created it.</summary>
public sealed record IssuedAgentKey(int Id, string KeyName, string PlaintextKey);

/// <summary>
/// Verifies the <c>X-Api-Key</c> header the discovery agents authenticate with.
/// </summary>
/// <remarks>
/// Agents cannot hold a JWT — they run unattended as LocalSystem on hundreds of
/// machines with no user to sign in as, and a token that never expires is a
/// password with extra steps. A revocable per-batch key is the honest shape.
/// <para>
/// Keys are stored hashed with a clear prefix. The prefix makes a key
/// identifiable and revocable in the UI without anybody needing to know it; the
/// hash means a database copy does not let the holder post inventory.
/// </para>
/// </remarks>
internal sealed class AgentApiKeyAuthenticator(
    AmsDbContext db,
    IPasswordHasher<object> hasher,
    IClock clock)
{
    /// <summary>Characters of the key kept in clear for identification.</summary>
    private const int PrefixLength = 8;

    /// <summary>Returns the key row if the header is valid, otherwise null.</summary>
    public async Task<AgentApiKey?> AuthenticateAsync(string? presentedKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(presentedKey) || presentedKey.Length <= PrefixLength)
        {
            return null;
        }

        string prefix = presentedKey[..PrefixLength];

        // Narrowed by prefix, then verified by hash. Without the prefix this
        // would have to hash-compare against every key ever issued on every
        // heartbeat, which at a five-minute interval across a fleet is a lot of
        // PBKDF2 for something that should be a seek.
        List<AgentApiKey> candidates = await db.Set<AgentApiKey>()
            .Where(key => key.KeyPrefix == prefix && key.IsActive && key.RevokedOnUtc == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (AgentApiKey candidate in candidates)
        {
            if (hasher.VerifyHashedPassword(candidate, candidate.KeyHash, presentedKey)
                == PasswordVerificationResult.Failed)
            {
                continue;
            }

            candidate.LastUsedOnUtc = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return candidate;
        }

        return null;
    }

    /// <summary>Issues a key. The plaintext is returned once and never recoverable afterwards.</summary>
    public async Task<IssuedAgentKey> IssueAsync(string keyName, CancellationToken cancellationToken)
    {
        // URL-safe so it survives being pasted into appsettings.json and passed
        // as a header without escaping.
        string plaintext = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        AgentApiKey key = new()
        {
            KeyName = keyName,
            KeyPrefix = plaintext[..PrefixLength],
            IsActive = true,
        };

        key.KeyHash = hasher.HashPassword(key, plaintext);

        db.Add(key);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new IssuedAgentKey(key.Id, keyName, plaintext);
    }
}

/// <summary>
/// Rejects agent requests that do not present a valid key.
/// </summary>
/// <remarks>
/// An endpoint filter rather than middleware, so it applies to exactly the two
/// agent routes and cannot accidentally start guarding — or stop guarding — the
/// rest of the API when route order changes.
/// </remarks>
internal sealed class AgentApiKeyFilter : IEndpointFilter
{
    public const string HeaderName = "X-Api-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        AgentApiKeyAuthenticator authenticator = context.HttpContext.RequestServices
            .GetRequiredService<AgentApiKeyAuthenticator>();

        string? presented = context.HttpContext.Request.Headers[HeaderName];

        AgentApiKey? key = await authenticator
            .AuthenticateAsync(presented, context.HttpContext.RequestAborted)
            .ConfigureAwait(false);

        if (key is null)
        {
            return TypedResults.Problem(
                "A valid agent API key is required.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        return await next(context).ConfigureAwait(false);
    }
}
