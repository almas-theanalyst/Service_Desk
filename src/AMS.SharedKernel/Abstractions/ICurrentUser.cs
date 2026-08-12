namespace AMS.SharedKernel.Abstractions;

/// <summary>
/// Who is asking, and how far they can see.
/// </summary>
/// <remarks>
/// Branch scoping is applied per request inside query handlers, never as a
/// global EF query filter — the schema appendix is explicit that a
/// model-level filter reading request state behaves differently in background
/// jobs, where there is no caller at all.
/// </remarks>
public interface ICurrentUser
{
    int Id { get; }

    string Username { get; }

    /// <summary>Head office. When true, <see cref="BranchIds"/> is not consulted.</summary>
    bool HasAllBranches { get; }

    IReadOnlySet<int> BranchIds { get; }

    /// <summary>
    /// Capability names, already resolved to the effective set (role union
    /// minus per-user denies). Never a role name — docs/01 §2 rule 6.
    /// </summary>
    IReadOnlySet<string> Capabilities { get; }
}
