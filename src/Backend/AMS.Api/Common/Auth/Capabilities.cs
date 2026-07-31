namespace AMS.Api.Common.Auth;

/// <summary>
/// Every capability the API authorises against. Constants, not magic strings —
/// a typo in a policy name silently grants or denies access, and neither
/// failure announces itself.
/// </summary>
/// <remarks>
/// Capabilities are the fixed vocabulary; roles are data. A user holds many
/// roles and their effective capability set is the union of those roles' grants,
/// plus any explicit per-user grant, minus any explicit per-user deny. See
/// <c>Modules/Identity/Domain/CapabilityResolver</c>.
/// </remarks>
public static class Capabilities
{
    public const string AssetView = "asset.view";
    public const string AssetEdit = "asset.edit";
    public const string AssetScrap = "asset.scrap";
    public const string AllocationView = "allocation.view";
    public const string AllocationApprove = "allocation.approve";
    public const string AllocationRequestReturn = "allocation.request-return";
    public const string RequestView = "request.view";
    public const string RequestCreate = "request.create";
    public const string RequestAssign = "request.assign";
    public const string MovementView = "movement.view";
    public const string MovementCreate = "movement.create";
    public const string MovementReceive = "movement.receive";
    public const string TransferView = "transfer.view";
    public const string TransferApprove = "transfer.approve";
    public const string VerificationView = "verification.view";
    public const string VerificationRecord = "verification.record";
    public const string VerificationCycleManage = "verification.cycle-manage";
    public const string ContractManage = "contract.manage";
    public const string OrganizationView = "organization.view";
    public const string OrganizationEdit = "organization.edit";
    public const string CustomFieldManage = "custom-field.manage";
    public const string AppAccessManage = "app-access.manage";
    public const string ReportView = "report.view";
    public const string SapManage = "sap.manage";
    public const string DeviceView = "device.view";
    public const string DeviceManage = "device.manage";
    public const string SettingsManage = "settings.manage";
    public const string QrLabelPrint = "qr-label.print";
    public const string AcknowledgementManage = "acknowledgement.manage";
    public const string UserManage = "user.manage";

    /// <summary>
    /// The whole vocabulary, read off this class by reflection.
    /// </summary>
    /// <remarks>
    /// Reflected rather than hand-listed so the seeder that populates
    /// <c>Identity.Capability</c> can never drift from the constants the
    /// endpoints actually use — a capability referenced by an endpoint but
    /// missing from the registry would deny everyone, silently, forever.
    /// </remarks>
    public static readonly IReadOnlyList<string> All =
        [.. typeof(Capabilities)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(field => field is { IsLiteral: true, IsInitOnly: false } && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .OrderBy(name => name, StringComparer.Ordinal)];
}

/// <summary>
/// The four roles Schema v2 ships with. These are seed data, not an enum —
/// an administrator can add roles, and a user can hold several at once.
/// </summary>
public static class WellKnownRoles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string BranchAdmin = "BranchAdmin";
    public const string Technician = "Technician";
    public const string Employee = "Employee";

    /// <summary>
    /// Capabilities each shipped role starts with. Applied once when the role is
    /// first created; after that the role's grants live in
    /// <c>Identity.RoleCapability</c> and are an administrator's to change.
    /// </summary>
    public static IReadOnlyList<string> DefaultCapabilitiesFor(string role) => role switch
    {
        SuperAdmin => Capabilities.All,
        BranchAdmin =>
        [
            Capabilities.AssetView, Capabilities.AssetEdit, Capabilities.AssetScrap,
            Capabilities.AllocationView, Capabilities.AllocationApprove,
            Capabilities.RequestView, Capabilities.RequestCreate, Capabilities.RequestAssign,
            Capabilities.MovementView, Capabilities.MovementCreate, Capabilities.MovementReceive,
            Capabilities.TransferView, Capabilities.TransferApprove,
            Capabilities.VerificationView, Capabilities.VerificationRecord,
            Capabilities.VerificationCycleManage,
            Capabilities.OrganizationView, Capabilities.OrganizationEdit,
            Capabilities.AppAccessManage, Capabilities.ReportView,
            Capabilities.QrLabelPrint, Capabilities.AcknowledgementManage,
        ],
        Technician =>
        [
            Capabilities.AssetView,
            Capabilities.RequestView, Capabilities.RequestCreate, Capabilities.RequestAssign,
            Capabilities.VerificationView, Capabilities.VerificationRecord,
            Capabilities.QrLabelPrint,
        ],
        Employee =>
        [
            Capabilities.AllocationView, Capabilities.AllocationRequestReturn,
            Capabilities.RequestView, Capabilities.RequestCreate,
        ],
        _ => [],
    };

    public static readonly IReadOnlyList<string> All =
        [SuperAdmin, BranchAdmin, Technician, Employee];
}
