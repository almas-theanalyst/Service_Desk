namespace AMS.Api.Modules.Identity.Domain;

/// <summary>
/// Turns a user's roles and overrides into the flat capability set the rest of
/// the system authorises against.
/// </summary>
/// <remarks>
/// Deliberately a pure function over already-loaded data: the resolution rule is
/// the part that has to be provably right, and it is easier to be sure of when
/// it cannot also be issuing queries. Precedence is deny → grant → roles, so a
/// deny placed on one person cannot be undone by adding them to another role,
/// which is the direction a mistake here should fail in.
/// </remarks>
public static class CapabilityResolver
{
    public static IReadOnlyCollection<string> Resolve(
        IEnumerable<IEnumerable<string>> roleCapabilities,
        IEnumerable<UserCapabilityOverride> overrides)
    {
        ArgumentNullException.ThrowIfNull(roleCapabilities);
        ArgumentNullException.ThrowIfNull(overrides);

        HashSet<string> effective = new(StringComparer.Ordinal);

        foreach (IEnumerable<string> capabilities in roleCapabilities)
        {
            effective.UnionWith(capabilities);
        }

        UserCapabilityOverride[] userOverrides = [.. overrides];

        foreach (UserCapabilityOverride granted in userOverrides.Where(entry => entry.IsGranted))
        {
            effective.Add(granted.CapabilityName);
        }

        foreach (UserCapabilityOverride denied in userOverrides.Where(entry => !entry.IsGranted))
        {
            effective.Remove(denied.CapabilityName);
        }

        return [.. effective.OrderBy(name => name, StringComparer.Ordinal)];
    }
}
