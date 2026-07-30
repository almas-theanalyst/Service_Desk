namespace AssetDiscoveryAgent.Time;

/// <summary>The production <see cref="IClock"/>, reading the machine's own clock.</summary>
internal sealed class SystemClock : IClock
{
    // RS0030: DateTime.UtcNow and TimeProvider.System are banned so that no collector
    // or worker reads the clock directly and every timestamp the agent sends can be
    // controlled in a test. This class is the single implementation the ban exists to
    // funnel everything through — the ambient provider has to be touched exactly once,
    // and this is the line. Suppressed here and nowhere else in the agent.
#pragma warning disable RS0030
    public DateTime UtcNow => TimeProvider.System.GetUtcNow().UtcDateTime;
#pragma warning restore RS0030
}
