using AMS.Api.Common.Abstractions;

namespace AMS.Api.Common.Modules;

/// <summary>
/// The modules active in this instance, discovered once at startup.
/// Held so endpoint mapping runs over exactly the same set that was registered.
/// </summary>
internal sealed class ModuleRegistry(IReadOnlyList<IModule> modules)
{
    public IReadOnlyList<IModule> Modules { get; } = modules;
}
