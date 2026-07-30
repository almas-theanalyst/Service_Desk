using Microsoft.AspNetCore.Authorization;

namespace AMS.Api.Common.Auth;

/// <summary>An authorization requirement for one <see cref="Capabilities"/> constant.</summary>
internal sealed class CapabilityRequirement(string capability) : IAuthorizationRequirement
{
    public string Capability { get; } = capability;
}

/// <summary>
/// Passes when the caller's effective capability set contains the requirement.
/// </summary>
/// <remarks>
/// The set was resolved at sign-in from every role the user holds, plus their
/// per-user grants and denies, and written into the token as
/// <see cref="AmsClaimTypes.Capability"/> claims. Checking the resolved set
/// rather than re-deriving it per request keeps a role change from costing a
/// database round trip on every call; the cost is that widening a role takes
/// effect at the user's next sign-in.
/// </remarks>
internal sealed class CapabilityHandler : AuthorizationHandler<CapabilityRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        CapabilityRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);

        if (context.User.HasClaim(AmsClaimTypes.Capability, requirement.Capability))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
