using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Identity.Domain;

/// <summary>
/// A named bundle of capabilities. Data, not an enum — an administrator can add
/// roles, and a user holds as many as the job needs.
/// </summary>
public sealed class Role : IAuditable
{
    public int Id { get; set; }

    public string RoleName { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>
    /// True for the four roles the system ships with. They can be re-granted but
    /// not deleted — an allocation approved by "BranchAdmin" should still say so
    /// after someone tidies the role list.
    /// </summary>
    public bool IsSystemRole { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<RoleCapability> Capabilities { get; } = [];

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>One capability granted to one role.</summary>
public sealed class RoleCapability
{
    public int RoleId { get; set; }

    public Role? Role { get; set; }

    /// <summary>A value from <see cref="Common.Auth.Capabilities"/>.</summary>
    public string CapabilityName { get; set; } = string.Empty;
}

/// <summary>
/// The capability vocabulary as rows, so an administration screen can list what
/// exists without the UI hard-coding a copy of the constants.
/// </summary>
public sealed class Capability
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Module the capability belongs to, for grouping in the role editor.</summary>
    public string Module { get; set; } = string.Empty;

    public string? Description { get; set; }
}

/// <summary>Membership: this user holds this role.</summary>
public sealed class UserRole
{
    public int UserId { get; set; }

    public User? User { get; set; }

    public int RoleId { get; set; }

    public Role? Role { get; set; }
}

/// <summary>Reach: this user may act in this branch.</summary>
public sealed class UserBranch
{
    public int UserId { get; set; }

    public User? User { get; set; }

    /// <summary><c>Organization.Location.Id</c>.</summary>
    public int LocationId { get; set; }

    /// <summary>
    /// The branch this user defaults to for new records. Exactly one of a
    /// user's branches carries this; the UI opens on it.
    /// </summary>
    public bool IsPrimary { get; set; }
}

/// <summary>
/// A per-user exception to what their roles grant.
/// </summary>
/// <remarks>
/// Exists so one person needing one extra permission does not become a new role
/// that then accumulates members. Denies win over grants, and both win over
/// roles — see <see cref="CapabilityResolver"/>.
/// </remarks>
public sealed class UserCapabilityOverride
{
    public int UserId { get; set; }

    public User? User { get; set; }

    public string CapabilityName { get; set; } = string.Empty;

    /// <summary>True grants the capability, false takes it away despite the user's roles.</summary>
    public bool IsGranted { get; set; }

    /// <summary>Why. An override with no reason is one nobody can safely remove later.</summary>
    public string? Reason { get; set; }
}
