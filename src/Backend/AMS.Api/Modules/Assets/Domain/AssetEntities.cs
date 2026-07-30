using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Assets.Domain;

/// <summary>An asset category. Hierarchical — "Gaming Laptop" under "Laptop".</summary>
public sealed class AssetCategory
{
    public int Id { get; set; }

    public string CategoryName { get; set; } = string.Empty;

    public int? ParentCategoryId { get; set; }

    public AssetCategory? ParentCategory { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>A lifecycle status: In Stock, Allocated, In Transit, Under Repair, Scrapped.</summary>
public sealed class AssetStatus
{
    public int Id { get; set; }

    public string StatusName { get; set; } = string.Empty;

    /// <summary>Scrapped and Disposed are terminal — nothing may be allocated from them.</summary>
    public bool IsTerminal { get; set; }

    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// The asset registry row. Soft-deleted, never removed — allocations, events
/// and audit rows point at it long after it leaves service.
/// </summary>
public sealed class Asset : IAuditable, ISoftDeletable, IConcurrencyTracked, IBranchScoped
{
    public int Id { get; set; }

    public string AssetNumber { get; set; } = string.Empty;

    public string AssetName { get; set; } = string.Empty;

    public string? SerialNumber { get; set; }

    /// <summary>Reported by the discovery agent. The fallback match key when BIOS serial does not resolve.</summary>
    public string? Hostname { get; set; }

    public int AssetCategoryId { get; set; }

    public AssetCategory? AssetCategory { get; set; }

    public int AssetStatusId { get; set; }

    public AssetStatus? AssetStatus { get; set; }

    /// <summary><c>Organization.Location.Id</c> the asset currently sits at.</summary>
    public int? CurrentLocationId { get; set; }

    /// <summary><c>Organization.Employee.Id</c> currently holding it, when allocated.</summary>
    public int? CurrentEmployeeId { get; set; }

    public int? DepartmentId { get; set; }

    public string? CostCenter { get; set; }

    /// <summary>When the organisation acquired it. Ageing is computed from this and nothing else.</summary>
    public DateOnly? AcquisitionDate { get; set; }

    /// <summary>Unique tag value encoded on the printed label.</summary>
    public string? QrCodeValue { get; set; }

    public string? BarcodeValue { get; set; }

    /// <summary>Asset number in an external ERP. Kept separate — mixing it into AssetNumber loses both.</summary>
    public string? ErpAssetNumber { get; set; }

    /// <summary>SAP is the system of record for this and the financial fields; the UI shows them read-only.</summary>
    public string? SapAssetNumber { get; set; }

    public string? SapAssetClass { get; set; }

    public string? SapPlant { get; set; }

    public DateTime? LastSapSyncOnUtc { get; set; }

    public DateOnly? CalibrationStartDate { get; set; }

    public DateOnly? CalibrationEndDate { get; set; }

    public DateTime? LastPhysicalCheckOnUtc { get; set; }

    public string? Remarks { get; set; }

    public bool IsDeleted { get; set; }

    public int? LocationId => CurrentLocationId;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
    public byte[]? RowVersion { get; set; }
}

/// <summary>
/// The append-only lifecycle stream: Created, Allocated, Returned, Shipped,
/// Received, Repaired, Scrapped, PhysicallyVerified, AgentInventory.
/// </summary>
/// <remarks>
/// Never updated and never deleted. Written in the same transaction as the state
/// change it describes — an event stream that can lag the rows it describes is
/// worse than none, because it is believed.
/// <para>
/// Name snapshots sit beside the real foreign keys so the timeline still reads
/// correctly after an employee is renamed or a branch is recoded, while staying
/// joinable.
/// </para>
/// </remarks>
public sealed class AssetEvent
{
    public long Id { get; set; }

    public int AssetId { get; set; }

    public Asset? Asset { get; set; }

    public string EventType { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public DateTime EventOnUtc { get; set; }

    public string PerformedBy { get; set; } = string.Empty;

    public int? EmployeeId { get; set; }

    /// <summary>Employee name as it read when the event happened.</summary>
    public string? EmployeeNameSnapshot { get; set; }

    public int? LocationId { get; set; }

    public string? LocationNameSnapshot { get; set; }

    /// <summary>Source record, so the timeline can link back to what caused the entry.</summary>
    public int? AllocationId { get; set; }

    public int? MovementId { get; set; }

    public int? ServiceRequestId { get; set; }

    public int? ContractId { get; set; }
}

/// <summary>Hardware specification. 1:1 with the asset; the discovery agent keeps it current.</summary>
public sealed class AssetHardwareDetail : IAuditable
{
    public int AssetId { get; set; }

    public Asset? Asset { get; set; }

    public string? Make { get; set; }

    public string? Model { get; set; }

    public string? ChassisType { get; set; }

    public string? Processor { get; set; }

    /// <summary>Numeric, not "16 GB" — the exception report "under 8 GB" has to be a comparison.</summary>
    public int? MemoryGb { get; set; }

    public int? StorageGb { get; set; }

    public string? MonitorModel { get; set; }

    public string? MonitorSerialNumber { get; set; }

    public string? MacAddress { get; set; }

    public string? IpAddress { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>Operating system and installed platform software. 1:1 with the asset.</summary>
public sealed class AssetSoftwareDetail : IAuditable
{
    public int AssetId { get; set; }

    public Asset? Asset { get; set; }

    public string? OperatingSystem { get; set; }

    public string? OperatingSystemBuild { get; set; }

    public string? Architecture { get; set; }

    public string? OfficeVersion { get; set; }

    public string? Antivirus { get; set; }

    /// <summary>Encrypted with a key outside the database — a licence key in plaintext is a licence key leaked.</summary>
    public byte[]? OsKeyEncrypted { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>Purchase and warranty. 1:1 with the asset; SAP owns these once sync is live.</summary>
public sealed class AssetPurchaseDetail : IAuditable
{
    public int AssetId { get; set; }

    public Asset? Asset { get; set; }

    public int? VendorId { get; set; }

    public string? PurchaseOrderNumber { get; set; }

    public string? InvoiceNumber { get; set; }

    public DateOnly? PurchaseDate { get; set; }

    /// <summary>Decimal, never floating point — this figure reaches SAP financial postings.</summary>
    public decimal? PurchaseCost { get; set; }

    public DateOnly? WarrantyStartDate { get; set; }

    public DateOnly? WarrantyEndDate { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}
