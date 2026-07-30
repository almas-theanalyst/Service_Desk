using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace AMS.Api.Common.Auth;

/// <summary>
/// Turns any capability name into a policy on demand, so capabilities never
/// have to be registered one by one at startup — adding a constant to
/// <see cref="Capabilities"/> and using it on an endpoint is the whole change.
/// </summary>
internal sealed class CapabilityPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        AuthorizationPolicy? configured = await base.GetPolicyAsync(policyName).ConfigureAwait(false);

        if (configured is not null)
        {
            return configured;
        }

        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new CapabilityRequirement(policyName))
            .Build();
    }
}
