namespace AMS.Api.Modules.ServiceDesk.Domain;

/// <summary>The transitions a ticket can make, and what each one is called.</summary>
public enum RequestTransition
{
    Assign = 0,
    Start = 1,
    Hold = 2,
    Resume = 3,
    Resolve = 4,
    Close = 5,
    Reject = 6,
    Reopen = 7,
}

/// <summary>
/// Which ticket states each transition may move between.
/// </summary>
/// <remarks>
/// A pure lookup over status <em>names</em>, deliberately: statuses are lookup
/// rows an administrator can add to, so this cannot be an enum-to-enum table.
/// What it encodes is the shape of the workflow, not the list of statuses.
/// <para>
/// Kept out of the endpoint so the matrix can be tested exhaustively without a
/// database. The interesting property is not that a legal transition works — it
/// is that every illegal one is refused, and there are far more of those.
/// </para>
/// </remarks>
public static class RequestStatusMachine
{
    /// <summary>Status names the workflow knows by name rather than by flag.</summary>
    public const string Open = "Open";
    public const string Assigned = "Assigned";
    public const string InProgress = "InProgress";
    public const string OnHold = "OnHold";
    public const string Resolved = "Resolved";
    public const string Closed = "Closed";
    public const string Rejected = "Rejected";

    /// <summary>
    /// Legal source states for each transition, and the state it lands in.
    /// </summary>
    /// <remarks>
    /// Resolve is reachable from InProgress and OnHold but not from Open: a
    /// ticket nobody ever picked up should not be closable as "resolved", or
    /// the queue can be emptied without any work happening.
    /// </remarks>
    private static readonly Dictionary<RequestTransition, (string[] From, string To)> Transitions = new()
    {
        [RequestTransition.Assign] = ([Open, Assigned, InProgress, OnHold], Assigned),
        [RequestTransition.Start] = ([Assigned, OnHold], InProgress),
        [RequestTransition.Hold] = ([InProgress], OnHold),
        [RequestTransition.Resume] = ([OnHold], InProgress),
        [RequestTransition.Resolve] = ([InProgress, OnHold], Resolved),
        [RequestTransition.Close] = ([Resolved], Closed),
        [RequestTransition.Reject] = ([Open, Assigned], Rejected),
        // Reopening is what makes "resolved" safe to use: a resolution the
        // requester disagrees with goes back to the queue rather than needing a
        // duplicate ticket that loses the history.
        [RequestTransition.Reopen] = ([Resolved, Closed, Rejected], Open),
    };

    /// <summary>Whether <paramref name="transition"/> is legal from <paramref name="currentStatus"/>.</summary>
    public static bool CanTransition(string currentStatus, RequestTransition transition) =>
        Transitions.TryGetValue(transition, out (string[] From, string To) rule)
        && rule.From.Contains(currentStatus, StringComparer.Ordinal);

    /// <summary>The status a transition lands in, or null when it is not legal from here.</summary>
    public static string? Target(string currentStatus, RequestTransition transition) =>
        CanTransition(currentStatus, transition)
            ? Transitions[transition].To
            : null;

    /// <summary>Every status this transition may be applied from — for the error message.</summary>
    public static IReadOnlyCollection<string> LegalSources(RequestTransition transition) =>
        Transitions.TryGetValue(transition, out (string[] From, string To) rule) ? rule.From : [];
}
