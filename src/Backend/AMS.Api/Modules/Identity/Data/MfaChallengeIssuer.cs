using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AMS.Api.Common.Auth;
using AMS.Api.Common.Time;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AMS.Api.Modules.Identity.Data;

/// <summary>
/// Issues and validates the short-lived token handed out after a correct
/// password but before the second factor.
/// </summary>
/// <remarks>
/// A separate audience from the access token, deliberately: a challenge token
/// must be useless against every other endpoint. If it were merely an access
/// token with a flag, one endpoint forgetting to check the flag would be a
/// complete MFA bypass; with a distinct audience the bearer middleware rejects
/// it everywhere by default, and only the verify endpoint opts in.
/// </remarks>
internal sealed class MfaChallengeIssuer(IOptions<JwtOptions> options, IClock clock)
{
    /// <summary>Audience that marks a token as "password accepted, second factor outstanding".</summary>
    public const string ChallengeAudience = "ams-mfa-challenge";

    /// <summary>
    /// How long the user has to type the code. Long enough to fetch a phone,
    /// short enough that a challenge left on screen is not a standing invitation.
    /// </summary>
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    private readonly JwtOptions _options = options.Value;

    public string Issue(int userId)
    {
        SigningCredentials credentials = new(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey)),
            SecurityAlgorithms.HmacSha256);

        JwtSecurityToken token = new(
            issuer: _options.Issuer,
            audience: ChallengeAudience,
            claims:
            [
                new Claim(AmsClaimTypes.UserId, userId.ToString(CultureInfo.InvariantCulture)),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)),
            ],
            notBefore: clock.UtcNow,
            expires: clock.UtcNow.Add(ChallengeLifetime),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>Returns the user id a challenge token was issued for, or null if it is not a valid challenge.</summary>
    public int? ReadUserId(string challengeToken)
    {
        TokenValidationParameters parameters = new()
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = _options.Issuer,
            ValidAudience = ChallengeAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey)),
            ClockSkew = TimeSpan.Zero,
        };

        try
        {
            ClaimsPrincipal principal = new JwtSecurityTokenHandler()
                .ValidateToken(challengeToken, parameters, out _);

            return int.TryParse(
                principal.FindFirstValue(AmsClaimTypes.UserId),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int userId)
                ? userId
                : null;
        }
        catch (SecurityTokenException)
        {
            // Expired, wrong audience, tampered signature — all the same answer
            // to the caller: start again.
            return null;
        }
        catch (ArgumentException)
        {
            // A string that is not a JWT at all does not reach the validator's
            // own exception type — it fails argument validation first. Without
            // this the endpoint returned 500 for the easiest possible bad input,
            // which is both a worse answer and a louder one than it deserves.
            return null;
        }
    }
}
