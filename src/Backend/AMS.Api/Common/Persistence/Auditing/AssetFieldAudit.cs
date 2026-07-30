namespace AMS.Api.Common.Persistence.Auditing;

/// <summary>
/// One column change on one row: what it was, what it became, who changed it.
/// Written by <see cref="AuditSaveChangesInterceptor"/> from EF's change
/// tracker, so it captures edits made anywhere without each feature having to
/// remember to log them.
/// </summary>
/// <remarks>
/// This is the field-level trail (Module 9). It is distinct from
/// <c>AssetEvents</c>, which is the business-meaningful lifecycle stream —
/// "Allocated to Arun Prakash", not "CurrentEmployeeId 3 → 7". Both exist
/// because each answers a question the other cannot: the timeline is for
/// people, the field audit is for disputes.
/// </remarks>
public sealed class AssetFieldAudit
{
    public long Id { get; set; }

    /// <summary>Table the changed row belongs to.</summary>
    public string EntityName { get; set; } = string.Empty;

    /// <summary>Primary key of the changed row, as text — the trail spans tables with different key types.</summary>
    public string EntityId { get; set; } = string.Empty;

    /// <summary>Asset the change concerns, when it can be attributed to one. Drives the per-asset view.</summary>
    public int? AssetId { get; set; }

    public string FieldName { get; set; } = string.Empty;

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public DateTime ChangedOnUtc { get; set; }

    public string ChangedBy { get; set; } = string.Empty;
}
