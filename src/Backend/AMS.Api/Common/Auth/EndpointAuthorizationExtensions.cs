namespace AMS.Api.Common.Auth;

/// <summary>
/// The one way an endpoint declares what it needs. Reads at the call site as
/// <c>.RequireCapability(Capabilities.AssetEdit)</c>, which is checkable by eye.
/// </summary>
public static class EndpointAuthorizationExtensions
{
    public static TBuilder RequireCapability<TBuilder>(this TBuilder builder, string capability)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.RequireAuthorization(capability);

        return builder;
    }
}
