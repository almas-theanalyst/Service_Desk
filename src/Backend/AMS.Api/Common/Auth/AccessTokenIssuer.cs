using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AMS.Api.Common.Time;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AMS.Api.Common.Auth;

/// <summary>
/// Details a token is issued for. Roles, branches and capabilities are all sets:
/// a user may hold several roles at once and be scoped to several branches.
/// </summary>
public sealed record AccessTokenSubject(
    int UserId,
    string Username,
    string DisplayName,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Capabilities,
    IReadOnlyCollection<int> BranchIds,
    bool HasAllBranches,
    int? EmployeeId);

/// <summary>An issued token and the instant it stops being accepted.</summary>
public sealed record AccessToken(string Token, DateTime ExpiresOnUtc);

/// <summary>Signs access tokens. The only place a JWT is created.</summary>
internal sealed class AccessTokenIssuer(IOptions<JwtOptions> options, IClock clock)
{
    private readonly JwtOptions _options = options.Value;

    public AccessToken Issue(AccessTokenSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);

        DateTime expiresOnUtc = clock.UtcNow.AddMinutes(_options.LifetimeMinutes);

        List<Claim> claims =
        [
            new(JwtRegisteredClaimNames.Sub, subject.Username),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, subject.DisplayName),
            new(AmsClaimTypes.UserId, subject.UserId.ToString(CultureInfo.InvariantCulture)),
        ];

        claims.AddRange(subject.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        claims.AddRange(subject.Capabilities.Select(capability => new Claim(AmsClaimTypes.Capability, capability)));

        if (subject.HasAllBranches)
        {
            // The flag, not the current branch list: a user granted every branch
            // should still see one opened after this token was issued.
            claims.Add(new Claim(AmsClaimTypes.AllBranches, bool.TrueString));
        }
        else
        {
            claims.AddRange(subject.BranchIds.Select(
                branchId => new Claim(AmsClaimTypes.BranchId, branchId.ToString(CultureInfo.InvariantCulture))));
        }

        if (subject.EmployeeId is { } employeeId)
        {
            claims.Add(new Claim(AmsClaimTypes.EmployeeId, employeeId.ToString(CultureInfo.InvariantCulture)));
        }

        SigningCredentials credentials = new(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey)),
            SecurityAlgorithms.HmacSha256);

        JwtSecurityToken token = new(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: clock.UtcNow,
            expires: expiresOnUtc,
            signingCredentials: credentials);

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expiresOnUtc);
    }
}
