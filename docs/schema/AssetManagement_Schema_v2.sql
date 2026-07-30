/* ============================================================================
   IT ASSET MANAGEMENT SYSTEM - REDESIGNED SCHEMA v2
   SQL Server / EF Core compatible
   ----------------------------------------------------------------------------
   Design principles applied:
   1. Every relationship is a real FOREIGN KEY (int surrogate keys).
   2. No nvarchar(max) except genuinely long text (descriptions, remarks).
   3. Unique constraints on all natural keys (AssetNumber, EmployeeCode, etc.)
   4. Snapshot/denormalized name columns ONLY in immutable history tables,
      always alongside the FK.
   5. One unified history model (AssetEvents), one unified movement model
      (AssetMovements), one unified request model (ServiceRequests).
   6. Ageing is COMPUTED from AcquisitionDate - never stored as text.
   7. Status/type values live in lookup tables, not free text.
   8. Soft delete + audit columns + rowversion concurrency on core tables.
   9. Passwords stored as HASH only; SMTP/license secrets encrypted app-side.
   ============================================================================ */

/* ============================================================
   SECTION 0: CREATE DATABASE
   Run this script in SSMS / Azure Data Studio connected to the
   'master' database. It creates the DB (if missing) and all objects.
   ============================================================ */

USE master;
GO

IF DB_ID(N'AssetManagement') IS NULL
BEGIN
    CREATE DATABASE AssetManagement
    COLLATE SQL_Latin1_General_CP1_CI_AS;
END
GO

ALTER DATABASE AssetManagement SET RECOVERY FULL;              -- point-in-time restore
ALTER DATABASE AssetManagement SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;  -- fewer blocking issues for EF Core apps
GO

USE AssetManagement;
GO

/* ============================================================
   SECTION 1: CORE LOOKUPS
   ============================================================ */

CREATE TABLE Locations (
    Id              INT IDENTITY PRIMARY KEY,
    LocationCode    NVARCHAR(20)  NOT NULL,
    LocationName    NVARCHAR(100) NOT NULL,
    IsHeadOffice    BIT NOT NULL CONSTRAINT DF_Locations_HO DEFAULT 0,
    IsActive        BIT NOT NULL CONSTRAINT DF_Locations_Active DEFAULT 1,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_Locations_Created DEFAULT SYSUTCDATETIME(),
    CreatedBy       NVARCHAR(100) NULL,
    CONSTRAINT UQ_Locations_Code UNIQUE (LocationCode)
);

CREATE TABLE Departments (
    Id              INT IDENTITY PRIMARY KEY,
    DepartmentName  NVARCHAR(100) NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_Departments_Active DEFAULT 1,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_Departments_Created DEFAULT SYSUTCDATETIME(),
    CreatedBy       NVARCHAR(100) NULL,
    CONSTRAINT UQ_Departments_Name UNIQUE (DepartmentName)
);

CREATE TABLE AssetCategories (          -- replaces AssetTypes; supports hierarchy (Laptop -> Gaming Laptop)
    Id              INT IDENTITY PRIMARY KEY,
    CategoryName    NVARCHAR(100) NOT NULL,
    ParentCategoryId INT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_AssetCategories_Active DEFAULT 1,
    CONSTRAINT UQ_AssetCategories_Name UNIQUE (CategoryName),
    CONSTRAINT FK_AssetCategories_Parent FOREIGN KEY (ParentCategoryId) REFERENCES AssetCategories(Id)
);

CREATE TABLE AssetStatuses (
    Id              INT IDENTITY PRIMARY KEY,
    StatusName      NVARCHAR(50) NOT NULL,   -- In Stock, Allocated, In Transit, Under Repair, Scrapped...
    IsTerminal      BIT NOT NULL CONSTRAINT DF_AssetStatuses_Terminal DEFAULT 0,  -- Scrapped/Disposed = 1
    DisplayOrder    INT NOT NULL CONSTRAINT DF_AssetStatuses_Order DEFAULT 0,
    IsActive        BIT NOT NULL CONSTRAINT DF_AssetStatuses_Active DEFAULT 1,
    CONSTRAINT UQ_AssetStatuses_Name UNIQUE (StatusName)
);

CREATE TABLE Vendors (                  -- new: vendors referenced by purchases and contracts
    Id              INT IDENTITY PRIMARY KEY,
    VendorName      NVARCHAR(200) NOT NULL,
    ContactPerson   NVARCHAR(150) NULL,
    Email           NVARCHAR(256) NULL,
    Phone           NVARCHAR(30)  NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_Vendors_Active DEFAULT 1,
    CONSTRAINT UQ_Vendors_Name UNIQUE (VendorName)
);

CREATE TABLE CostCenters (              -- SAP cost centers for asset accountability
    Id              INT IDENTITY PRIMARY KEY,
    CostCenterCode  NVARCHAR(30)  NOT NULL,
    CostCenterName  NVARCHAR(150) NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_CostCenters_Active DEFAULT 1,
    CONSTRAINT UQ_CostCenters_Code UNIQUE (CostCenterCode)
);

CREATE TABLE Plants (                   -- SAP plants
    Id              INT IDENTITY PRIMARY KEY,
    PlantCode       NVARCHAR(20)  NOT NULL,
    PlantName       NVARCHAR(150) NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_Plants_Active DEFAULT 1,
    CONSTRAINT UQ_Plants_Code UNIQUE (PlantCode)
);

CREATE TABLE CustomerSites (            -- project / customer sites for installation assets
    Id              INT IDENTITY PRIMARY KEY,
    SiteCode        NVARCHAR(30)  NOT NULL,
    SiteName        NVARCHAR(200) NOT NULL,
    CustomerName    NVARCHAR(200) NULL,
    Address         NVARCHAR(500) NULL,
    GpsLatitude     DECIMAL(9,6)  NULL,
    GpsLongitude    DECIMAL(9,6)  NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_CustomerSites_Active DEFAULT 1,
    CONSTRAINT UQ_CustomerSites_Code UNIQUE (SiteCode)
);

CREATE TABLE Roles (
    Id              INT IDENTITY PRIMARY KEY,
    RoleName        NVARCHAR(50) NOT NULL,   -- SuperAdmin, BranchAdmin, Technician, Employee
    CONSTRAINT UQ_Roles_Name UNIQUE (RoleName)
);

/* ============================================================
   SECTION 2: PEOPLE  (single Employees table; Users = login layer)
   ============================================================ */

CREATE TABLE Employees (
    Id              INT IDENTITY PRIMARY KEY,
    EmployeeCode    NVARCHAR(30)  NOT NULL,      -- natural key, e.g. EMP0042
    FullName        NVARCHAR(150) NOT NULL,
    Email           NVARCHAR(256) NULL,
    Mobile          NVARCHAR(30)  NULL,
    Designation     NVARCHAR(100) NULL,
    DepartmentId    INT NULL,
    LocationId      INT NULL,
    ReportingManagerId INT NULL,                 -- self-reference replaces BranchManagers table
    IsActive        BIT NOT NULL CONSTRAINT DF_Employees_Active DEFAULT 1,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_Employees_Created DEFAULT SYSUTCDATETIME(),
    RowVer          ROWVERSION,
    CONSTRAINT UQ_Employees_Code UNIQUE (EmployeeCode),
    CONSTRAINT FK_Employees_Department FOREIGN KEY (DepartmentId) REFERENCES Departments(Id),
    CONSTRAINT FK_Employees_Location   FOREIGN KEY (LocationId)   REFERENCES Locations(Id),
    CONSTRAINT FK_Employees_Manager    FOREIGN KEY (ReportingManagerId) REFERENCES Employees(Id)
);
CREATE INDEX IX_Employees_Department ON Employees(DepartmentId);
CREATE INDEX IX_Employees_Location   ON Employees(LocationId);

CREATE TABLE Users (                     -- login accounts; 1:1 optional with Employees
    Id              INT IDENTITY PRIMARY KEY,
    EmployeeId      INT NULL,
    Username        NVARCHAR(100) NOT NULL,
    PasswordHash    NVARCHAR(500) NOT NULL,      -- PBKDF2 / bcrypt hash ONLY - never plaintext
    RoleId          INT NOT NULL,
    MustChangePassword BIT NOT NULL CONSTRAINT DF_Users_MustChange DEFAULT 1,
    IsLocked        BIT NOT NULL CONSTRAINT DF_Users_Locked DEFAULT 0,
    LastLoginOn     DATETIME2 NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_Users_Active DEFAULT 1,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_Users_Created DEFAULT SYSUTCDATETIME(),
    RowVer          ROWVERSION,
    CONSTRAINT UQ_Users_Username UNIQUE (Username),
    CONSTRAINT UQ_Users_Employee UNIQUE (EmployeeId),
    CONSTRAINT FK_Users_Employee FOREIGN KEY (EmployeeId) REFERENCES Employees(Id),
    CONSTRAINT FK_Users_Role     FOREIGN KEY (RoleId)     REFERENCES Roles(Id)
);

/* ============================================================
   SECTION 3: ASSETS  (single source of truth + ageing computed)
   ============================================================ */

CREATE TABLE Assets (
    Id              INT IDENTITY PRIMARY KEY,
    AssetNumber     NVARCHAR(50)  NOT NULL,      -- ONE canonical number (unique)
    ERPAssetNo      NVARCHAR(50)  NULL,          -- external ERP reference kept separate
    AssetName       NVARCHAR(200) NOT NULL,
    AssetCategoryId INT NOT NULL,
    AssetStatusId   INT NOT NULL,
    SerialNumber    NVARCHAR(100) NULL,
    Hostname        NVARCHAR(100) NULL,
    -- Fixed-asset tracking / SAP S/4HANA fields
    QRCodeValue     NVARCHAR(200) NULL,          -- unique value encoded in the printed QR label
    BarcodeValue    NVARCHAR(200) NULL,
    SAPAssetNumber  NVARCHAR(50)  NULL,          -- SAP asset master key (sync source)
    AssetClass      NVARCHAR(50)  NULL,          -- SAP asset class
    PlantId         INT NULL,
    CostCenterId    INT NULL,
    CapitalizationDate DATE NULL,
    CalibrationStartDate DATE NULL,
    CalibrationEndDate   DATE NULL,
    LastSapSyncOn   DATETIME2 NULL,
    CurrentLocationId INT NULL,
    CurrentEmployeeId INT NULL,                  -- who holds it now (kept in sync by allocation logic)
    AcquisitionDate DATE NULL,                   -- basis for ageing
    CommissionedDate DATE NULL,
    -- AGEING: computed, never stored text. Always correct, indexable via view.
    AgeInDays AS DATEDIFF(DAY, AcquisitionDate, CAST(GETUTCDATE() AS DATE)),
    Remarks         NVARCHAR(1000) NULL,
    UndertakingFormPath NVARCHAR(500) NULL,
    LastPhysicalCheckOn DATE NULL,
    LastPhysicalCheckBy NVARCHAR(150) NULL,
    IsDeleted       BIT NOT NULL CONSTRAINT DF_Assets_Deleted DEFAULT 0,   -- soft delete
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_Assets_Created DEFAULT SYSUTCDATETIME(),
    CreatedBy       NVARCHAR(100) NULL,
    ModifiedOn      DATETIME2 NULL,
    ModifiedBy      NVARCHAR(100) NULL,
    RowVer          ROWVERSION,                  -- optimistic concurrency for EF Core
    CONSTRAINT UQ_Assets_AssetNumber UNIQUE (AssetNumber),
    CONSTRAINT FK_Assets_Category FOREIGN KEY (AssetCategoryId) REFERENCES AssetCategories(Id),
    CONSTRAINT FK_Assets_Status   FOREIGN KEY (AssetStatusId)   REFERENCES AssetStatuses(Id),
    CONSTRAINT FK_Assets_Location FOREIGN KEY (CurrentLocationId) REFERENCES Locations(Id),
    CONSTRAINT FK_Assets_Employee FOREIGN KEY (CurrentEmployeeId) REFERENCES Employees(Id),
    CONSTRAINT FK_Assets_Plant      FOREIGN KEY (PlantId)      REFERENCES Plants(Id),
    CONSTRAINT FK_Assets_CostCenter FOREIGN KEY (CostCenterId) REFERENCES CostCenters(Id),
    CONSTRAINT CK_Assets_Calibration CHECK (CalibrationEndDate IS NULL OR CalibrationStartDate IS NULL
                                            OR CalibrationEndDate >= CalibrationStartDate)
);
CREATE UNIQUE INDEX UX_Assets_QRCode ON Assets(QRCodeValue) WHERE QRCodeValue IS NOT NULL;
CREATE UNIQUE INDEX UX_Assets_SAPNo  ON Assets(SAPAssetNumber) WHERE SAPAssetNumber IS NOT NULL;
CREATE INDEX IX_Assets_CostCenter ON Assets(CostCenterId);
CREATE INDEX IX_Assets_Category ON Assets(AssetCategoryId);
CREATE INDEX IX_Assets_Status   ON Assets(AssetStatusId);
CREATE INDEX IX_Assets_Location ON Assets(CurrentLocationId);
CREATE INDEX IX_Assets_Employee ON Assets(CurrentEmployeeId);
CREATE INDEX IX_Assets_Serial   ON Assets(SerialNumber) WHERE SerialNumber IS NOT NULL;

-- 1:1 detail tables (unchanged concept, tightened types)
CREATE TABLE AssetHardwareDetails (
    AssetId         INT PRIMARY KEY,             -- PK = FK enforces true 1:1
    Make            NVARCHAR(100) NULL,
    Model           NVARCHAR(100) NULL,
    Processor       NVARCHAR(100) NULL,
    MemoryGB        DECIMAL(6,1)  NULL,          -- numeric, not "8 GB" text
    StorageGB       DECIMAL(8,1)  NULL,
    CPUSerialNo     NVARCHAR(100) NULL,
    Monitor         NVARCHAR(100) NULL,
    MonitorSerialNo NVARCHAR(100) NULL,
    CONSTRAINT FK_HW_Asset FOREIGN KEY (AssetId) REFERENCES Assets(Id) ON DELETE CASCADE
);

CREATE TABLE AssetSoftwareDetails (
    AssetId         INT PRIMARY KEY,
    OS              NVARCHAR(100) NULL,
    OSKeyEncrypted  VARBINARY(512) NULL,         -- encrypt keys at rest
    MSOffice        NVARCHAR(100) NULL,
    MSOfficeKeyEncrypted VARBINARY(512) NULL,
    AutoCAD         NVARCHAR(100) NULL,
    Antivirus       NVARCHAR(100) NULL,
    CONSTRAINT FK_SW_Asset FOREIGN KEY (AssetId) REFERENCES Assets(Id) ON DELETE CASCADE
);

CREATE TABLE AssetPurchaseDetails (
    AssetId         INT PRIMARY KEY,
    VendorId        INT NULL,
    PONumber        NVARCHAR(100) NULL,
    PODate          DATE NULL,
    InvoiceNo       NVARCHAR(100) NULL,
    InvoiceDate     DATE NULL,
    PurchaseCost    DECIMAL(18,2) NULL,
    WarrantyStartDate DATE NULL,
    WarrantyEndDate DATE NULL,
    WarrantyType    NVARCHAR(50) NULL,           -- Warranty / AMC
    CONSTRAINT FK_Purchase_Asset  FOREIGN KEY (AssetId)  REFERENCES Assets(Id) ON DELETE CASCADE,
    CONSTRAINT FK_Purchase_Vendor FOREIGN KEY (VendorId) REFERENCES Vendors(Id),
    CONSTRAINT CK_Purchase_Warranty CHECK (WarrantyEndDate IS NULL OR WarrantyStartDate IS NULL
                                           OR WarrantyEndDate >= WarrantyStartDate)
);

/* ------------------------------------------------------------
   METADATA-DRIVEN CUSTOM FIELDS
   Admin defines fields per category (CPU for Laptop, Toner Type
   for Printer, Rack Unit for Server...) with type + validation
   rules. Dropdown options are managed data, and every asset
   value points at its definition. Replaces the loose
   name/value AssetCustomFields table.
   ------------------------------------------------------------ */

CREATE TABLE CustomFieldDefinitions (
    Id              INT IDENTITY PRIMARY KEY,
    FieldName       NVARCHAR(100) NOT NULL,      -- internal key, e.g. 'battery_health'
    DisplayName     NVARCHAR(150) NOT NULL,      -- shown in UI, e.g. 'Battery Health'
    FieldType       NVARCHAR(20)  NOT NULL,      -- Text / Number / Percentage / Date / Boolean / Dropdown
    AssetCategoryId INT NOT NULL,                -- which category this field belongs to
    IsRequired      BIT NOT NULL CONSTRAINT DF_CFD_Required DEFAULT 0,
    DefaultValue    NVARCHAR(500) NULL,
    MinValue        DECIMAL(18,4) NULL,          -- for Number/Percentage
    MaxValue        DECIMAL(18,4) NULL,
    ValidationRegex NVARCHAR(500) NULL,          -- for Text
    HelpText        NVARCHAR(300) NULL,
    DisplayOrder    INT NOT NULL CONSTRAINT DF_CFD_Order DEFAULT 0,
    IsActive        BIT NOT NULL CONSTRAINT DF_CFD_Active DEFAULT 1,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_CFD_Created DEFAULT SYSUTCDATETIME(),
    CreatedBy       NVARCHAR(100) NULL,
    CONSTRAINT FK_CFD_Category FOREIGN KEY (AssetCategoryId) REFERENCES AssetCategories(Id),
    CONSTRAINT UQ_CFD UNIQUE (AssetCategoryId, FieldName),   -- no duplicate field per category
    CONSTRAINT CK_CFD_Type CHECK (FieldType IN ('Text','Number','Percentage','Date','Boolean','Dropdown')),
    CONSTRAINT CK_CFD_MinMax CHECK (MinValue IS NULL OR MaxValue IS NULL OR MaxValue >= MinValue)
);
CREATE INDEX IX_CFD_Category ON CustomFieldDefinitions(AssetCategoryId) WHERE IsActive = 1;

CREATE TABLE CustomFieldOptions (                -- dropdown choices, admin-managed
    Id              INT IDENTITY PRIMARY KEY,
    FieldDefinitionId INT NOT NULL,
    OptionValue     NVARCHAR(200) NOT NULL,
    DisplayOrder    INT NOT NULL CONSTRAINT DF_CFO_Order DEFAULT 0,
    IsActive        BIT NOT NULL CONSTRAINT DF_CFO_Active DEFAULT 1,
    CONSTRAINT FK_CFO_Field FOREIGN KEY (FieldDefinitionId) REFERENCES CustomFieldDefinitions(Id) ON DELETE CASCADE,
    CONSTRAINT UQ_CFO UNIQUE (FieldDefinitionId, OptionValue)
);

CREATE TABLE AssetCustomValues (
    Id              INT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    FieldDefinitionId INT NOT NULL,
    Value           NVARCHAR(500) NULL,          -- canonical stored value (as text)
    ValueNumber     DECIMAL(18,4) NULL,          -- populated when FieldType is Number/Percentage
    ValueDate       DATE NULL,                   -- populated when FieldType is Date
    OptionId        INT NULL,                    -- populated when FieldType is Dropdown
    UpdatedOn       DATETIME2 NOT NULL CONSTRAINT DF_ACV_On DEFAULT SYSUTCDATETIME(),
    UpdatedBy       NVARCHAR(100) NULL,
    CONSTRAINT FK_ACV_Asset  FOREIGN KEY (AssetId) REFERENCES Assets(Id) ON DELETE CASCADE,
    CONSTRAINT FK_ACV_Field  FOREIGN KEY (FieldDefinitionId) REFERENCES CustomFieldDefinitions(Id),
    CONSTRAINT FK_ACV_Option FOREIGN KEY (OptionId) REFERENCES CustomFieldOptions(Id),
    CONSTRAINT UQ_ACV UNIQUE (AssetId, FieldDefinitionId)    -- one value per field per asset
);
CREATE INDEX IX_ACV_Field ON AssetCustomValues(FieldDefinitionId);
CREATE INDEX IX_ACV_Number ON AssetCustomValues(FieldDefinitionId, ValueNumber) WHERE ValueNumber IS NOT NULL;

/* ============================================================
   SECTION 4: ALLOCATION LIFECYCLE  (one table, full state machine)
   ============================================================ */

CREATE TABLE AssetAllocations (
    Id              INT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    EmployeeId      INT NOT NULL,
    AllocatedByUserId INT NOT NULL,
    AllocatedOn     DATETIME2 NOT NULL CONSTRAINT DF_Alloc_On DEFAULT SYSUTCDATETIME(),
    ExpectedReturnDate DATE NULL,                -- if applicable (temporary issue)
    -- Return flow: request -> images -> received. Status derived from dates, no redundant bit flags.
    ReturnRequestedOn DATETIME2 NULL,
    ReturnedOn      DATETIME2 NULL,
    ReceivedByUserId INT NULL,
    AllocationStatus AS (CASE WHEN ReturnedOn IS NOT NULL THEN 'Returned'
                              WHEN ReturnRequestedOn IS NOT NULL THEN 'ReturnRequested'
                              ELSE 'Active' END),
    Remarks         NVARCHAR(500) NULL,
    RowVer          ROWVERSION,
    CONSTRAINT FK_Alloc_Asset    FOREIGN KEY (AssetId)    REFERENCES Assets(Id),
    CONSTRAINT FK_Alloc_Employee FOREIGN KEY (EmployeeId) REFERENCES Employees(Id),
    CONSTRAINT FK_Alloc_By       FOREIGN KEY (AllocatedByUserId) REFERENCES Users(Id),
    CONSTRAINT FK_Alloc_RecvBy   FOREIGN KEY (ReceivedByUserId)  REFERENCES Users(Id),
    CONSTRAINT CK_Alloc_Dates CHECK (ReturnedOn IS NULL OR ReturnedOn >= AllocatedOn)
);
CREATE INDEX IX_Alloc_Asset    ON AssetAllocations(AssetId);
CREATE INDEX IX_Alloc_Employee ON AssetAllocations(EmployeeId);
-- Business rule: an asset can have only ONE open allocation at a time
CREATE UNIQUE INDEX UX_Alloc_OneActivePerAsset ON AssetAllocations(AssetId) WHERE ReturnedOn IS NULL;

CREATE TABLE AssetAllocationApprovals (          -- replaces AssetAssignRequests; tied to real allocation flow
    Id              INT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    RequestedForEmployeeId INT NOT NULL,
    RequestedByUserId INT NOT NULL,
    LocationId      INT NOT NULL,
    Status          NVARCHAR(30) NOT NULL CONSTRAINT DF_AllocAppr_Status DEFAULT 'Pending',
    BranchAdminRemarks NVARCHAR(500) NULL,
    SuperAdminRemarks  NVARCHAR(500) NULL,
    RequestedOn     DATETIME2 NOT NULL CONSTRAINT DF_AllocAppr_On DEFAULT SYSUTCDATETIME(),
    ActionOn        DATETIME2 NULL,
    ActionByUserId  INT NULL,
    ResultingAllocationId INT NULL,              -- link to allocation created on approval
    CONSTRAINT FK_AllocAppr_Asset    FOREIGN KEY (AssetId) REFERENCES Assets(Id),
    CONSTRAINT FK_AllocAppr_For      FOREIGN KEY (RequestedForEmployeeId) REFERENCES Employees(Id),
    CONSTRAINT FK_AllocAppr_By       FOREIGN KEY (RequestedByUserId) REFERENCES Users(Id),
    CONSTRAINT FK_AllocAppr_Location FOREIGN KEY (LocationId) REFERENCES Locations(Id),
    CONSTRAINT FK_AllocAppr_ActionBy FOREIGN KEY (ActionByUserId) REFERENCES Users(Id),
    CONSTRAINT FK_AllocAppr_Result   FOREIGN KEY (ResultingAllocationId) REFERENCES AssetAllocations(Id),
    CONSTRAINT CK_AllocAppr_Status CHECK (Status IN ('Pending','BranchApproved','Approved','Rejected','Cancelled'))
);
CREATE INDEX IX_AllocAppr_Status ON AssetAllocationApprovals(Status);

CREATE TABLE AssetReturnImages (
    Id              INT IDENTITY PRIMARY KEY,
    AllocationId    INT NOT NULL,                -- tied to the allocation, not loose AssetId
    ImagePath       NVARCHAR(500) NOT NULL,
    UploadedByUserId INT NOT NULL,
    UploadedOn      DATETIME2 NOT NULL CONSTRAINT DF_RetImg_On DEFAULT SYSUTCDATETIME(),
    Remarks         NVARCHAR(500) NULL,
    CONSTRAINT FK_RetImg_Alloc FOREIGN KEY (AllocationId) REFERENCES AssetAllocations(Id) ON DELETE CASCADE,
    CONSTRAINT FK_RetImg_User  FOREIGN KEY (UploadedByUserId) REFERENCES Users(Id)
);

/* ============================================================
   SECTION 5: MOVEMENTS  (unifies Transfers + Shipments + Handovers)
   ============================================================ */

CREATE TABLE AssetMovements (
    Id              INT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    MovementType    NVARCHAR(30) NOT NULL,       -- Transfer / Shipment / HandoverToHO
    FromLocationId  INT NOT NULL,
    ToLocationId    INT NOT NULL,
    SentByUserId    INT NOT NULL,
    SentOn          DATETIME2 NOT NULL CONSTRAINT DF_Move_Sent DEFAULT SYSUTCDATETIME(),
    CourierName     NVARCHAR(150) NULL,
    TrackingNumber  NVARCHAR(100) NULL,
    DeliveryChallanNo NVARCHAR(100) NULL,
    DeliveryChallanDate DATE NULL,
    InvoiceNo       NVARCHAR(100) NULL,
    InvoiceDate     DATE NULL,
    DocumentPath    NVARCHAR(500) NULL,
    Status          NVARCHAR(30) NOT NULL CONSTRAINT DF_Move_Status DEFAULT 'InTransit',
    ReceivedByUserId INT NULL,
    ReceivedOn      DATETIME2 NULL,
    ReceiveRemarks  NVARCHAR(500) NULL,
    Remarks         NVARCHAR(500) NULL,
    RowVer          ROWVERSION,
    CONSTRAINT FK_Move_Asset  FOREIGN KEY (AssetId)        REFERENCES Assets(Id),
    CONSTRAINT FK_Move_From   FOREIGN KEY (FromLocationId) REFERENCES Locations(Id),
    CONSTRAINT FK_Move_To     FOREIGN KEY (ToLocationId)   REFERENCES Locations(Id),
    CONSTRAINT FK_Move_SentBy FOREIGN KEY (SentByUserId)   REFERENCES Users(Id),
    CONSTRAINT FK_Move_RecvBy FOREIGN KEY (ReceivedByUserId) REFERENCES Users(Id),
    CONSTRAINT CK_Move_Type   CHECK (MovementType IN ('Transfer','Shipment','HandoverToHO')),
    CONSTRAINT CK_Move_Status CHECK (Status IN ('InTransit','Received','Cancelled')),
    CONSTRAINT CK_Move_Locations CHECK (FromLocationId <> ToLocationId)
);
CREATE INDEX IX_Move_Asset  ON AssetMovements(AssetId);
CREATE INDEX IX_Move_Status ON AssetMovements(Status);

/* ============================================================
   SECTION 5B: FIXED ASSET TRACKING
   Acknowledgements, site mapping, transfer approvals,
   QR + GPS physical verification, SAP S/4HANA sync
   ============================================================ */

-- Employee acknowledgement / consent with digital signature + manager approval
CREATE TABLE AssetAcknowledgements (
    Id              INT IDENTITY PRIMARY KEY,
    AllocationId    INT NOT NULL,
    ConsentFormPath NVARCHAR(500) NULL,          -- generated undertaking/consent PDF
    SignatureImagePath NVARCHAR(500) NULL,       -- employee digital signature capture
    SignedOn        DATETIME2 NULL,
    ManagerUserId   INT NULL,                    -- reporting manager approval
    ManagerApprovedOn DATETIME2 NULL,
    ManagerRemarks  NVARCHAR(500) NULL,
    Status          NVARCHAR(30) NOT NULL CONSTRAINT DF_Ack_Status DEFAULT 'PendingSignature',
    CONSTRAINT FK_Ack_Alloc   FOREIGN KEY (AllocationId) REFERENCES AssetAllocations(Id) ON DELETE CASCADE,
    CONSTRAINT FK_Ack_Manager FOREIGN KEY (ManagerUserId) REFERENCES Users(Id),
    CONSTRAINT UQ_Ack_Alloc UNIQUE (AllocationId),
    CONSTRAINT CK_Ack_Status CHECK (Status IN ('PendingSignature','PendingManagerApproval','Completed','Rejected'))
);

-- Installation assets mapped to customer/project sites
CREATE TABLE AssetSiteMappings (
    Id              INT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    CustomerSiteId  INT NOT NULL,
    InstalledOn     DATETIME2 NOT NULL CONSTRAINT DF_ASM_On DEFAULT SYSUTCDATETIME(),
    InstalledByUserId INT NOT NULL,
    RemovedOn       DATETIME2 NULL,
    Remarks         NVARCHAR(500) NULL,
    CONSTRAINT FK_ASM_Asset FOREIGN KEY (AssetId)        REFERENCES Assets(Id),
    CONSTRAINT FK_ASM_Site  FOREIGN KEY (CustomerSiteId) REFERENCES CustomerSites(Id),
    CONSTRAINT FK_ASM_User  FOREIGN KEY (InstalledByUserId) REFERENCES Users(Id)
);
CREATE UNIQUE INDEX UX_ASM_OneActiveSite ON AssetSiteMappings(AssetId) WHERE RemovedOn IS NULL;

-- Transfer requests: Employee->Employee, Dept->Dept, Branch->Branch, CostCenter->CostCenter
-- with approval, then execution updates mapping + optional physical movement + SAP sync.
CREATE TABLE AssetTransferRequests (
    Id              INT IDENTITY PRIMARY KEY,
    RequestNumber   NVARCHAR(30) NOT NULL,
    AssetId         INT NOT NULL,
    TransferType    NVARCHAR(30) NOT NULL,
    FromEmployeeId  INT NULL,  ToEmployeeId  INT NULL,
    FromDepartmentId INT NULL, ToDepartmentId INT NULL,
    FromLocationId  INT NULL,  ToLocationId  INT NULL,
    FromCostCenterId INT NULL, ToCostCenterId INT NULL,
    Reason          NVARCHAR(500) NULL,
    RequestedByUserId INT NOT NULL,
    RequestedOn     DATETIME2 NOT NULL CONSTRAINT DF_ATR_On DEFAULT SYSUTCDATETIME(),
    Status          NVARCHAR(30) NOT NULL CONSTRAINT DF_ATR_Status DEFAULT 'Pending',
    ApprovedByUserId INT NULL,
    ApprovedOn      DATETIME2 NULL,
    ApproverRemarks NVARCHAR(500) NULL,
    MovementId      INT NULL,                    -- physical shipment if branch transfer
    SapSyncStatus   NVARCHAR(20) NOT NULL CONSTRAINT DF_ATR_Sap DEFAULT 'NotRequired',  -- NotRequired/Pending/Synced/Failed
    RowVer          ROWVERSION,
    CONSTRAINT UQ_ATR_Number UNIQUE (RequestNumber),
    CONSTRAINT FK_ATR_Asset   FOREIGN KEY (AssetId) REFERENCES Assets(Id),
    CONSTRAINT FK_ATR_FromEmp FOREIGN KEY (FromEmployeeId) REFERENCES Employees(Id),
    CONSTRAINT FK_ATR_ToEmp   FOREIGN KEY (ToEmployeeId)   REFERENCES Employees(Id),
    CONSTRAINT FK_ATR_FromDep FOREIGN KEY (FromDepartmentId) REFERENCES Departments(Id),
    CONSTRAINT FK_ATR_ToDep   FOREIGN KEY (ToDepartmentId)   REFERENCES Departments(Id),
    CONSTRAINT FK_ATR_FromLoc FOREIGN KEY (FromLocationId) REFERENCES Locations(Id),
    CONSTRAINT FK_ATR_ToLoc   FOREIGN KEY (ToLocationId)   REFERENCES Locations(Id),
    CONSTRAINT FK_ATR_FromCC  FOREIGN KEY (FromCostCenterId) REFERENCES CostCenters(Id),
    CONSTRAINT FK_ATR_ToCC    FOREIGN KEY (ToCostCenterId)   REFERENCES CostCenters(Id),
    CONSTRAINT FK_ATR_ReqBy   FOREIGN KEY (RequestedByUserId) REFERENCES Users(Id),
    CONSTRAINT FK_ATR_ApprBy  FOREIGN KEY (ApprovedByUserId)  REFERENCES Users(Id),
    CONSTRAINT FK_ATR_Move    FOREIGN KEY (MovementId) REFERENCES AssetMovements(Id),
    CONSTRAINT CK_ATR_Type   CHECK (TransferType IN ('EmployeeToEmployee','DepartmentToDepartment','BranchToBranch','CostCenterToCostCenter')),
    CONSTRAINT CK_ATR_Status CHECK (Status IN ('Pending','Approved','Rejected','Completed','Cancelled'))
);
CREATE INDEX IX_ATR_Asset  ON AssetTransferRequests(AssetId);
CREATE INDEX IX_ATR_Status ON AssetTransferRequests(Status);

-- Physical verification campaigns (e.g. "Annual PV FY26")
CREATE TABLE PhysicalVerificationCycles (
    Id              INT IDENTITY PRIMARY KEY,
    CycleName       NVARCHAR(100) NOT NULL,
    StartDate       DATE NOT NULL,
    EndDate         DATE NULL,
    Status          NVARCHAR(20) NOT NULL CONSTRAINT DF_PVC_Status DEFAULT 'Active',  -- Active/Completed/Cancelled
    CreatedByUserId INT NOT NULL,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_PVC_On DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_PVC_Name UNIQUE (CycleName),
    CONSTRAINT FK_PVC_User FOREIGN KEY (CreatedByUserId) REFERENCES Users(Id),
    CONSTRAINT CK_PVC_Status CHECK (Status IN ('Active','Completed','Cancelled'))
);

-- One scan record per asset per cycle: QR scan + GPS + photo + condition
CREATE TABLE PhysicalVerifications (
    Id              INT IDENTITY PRIMARY KEY,
    CycleId         INT NOT NULL,
    AssetId         INT NOT NULL,
    ScannedQRValue  NVARCHAR(200) NULL,          -- raw scan; must match Assets.QRCodeValue
    VerifiedByUserId INT NOT NULL,               -- auditor/verifier (auto-recorded)
    VerifiedOn      DATETIME2 NOT NULL CONSTRAINT DF_PV_On DEFAULT SYSUTCDATETIME(),
    GpsLatitude     DECIMAL(9,6) NULL,           -- captured by mobile app
    GpsLongitude    DECIMAL(9,6) NULL,
    LocationId      INT NULL,                    -- branch at time of verification
    PhotoPath       NVARCHAR(500) NULL,          -- camera capture
    WorkingCondition NVARCHAR(20) NOT NULL,      -- Good / Repair / Scrap / Missing
    SerialVerified  BIT NOT NULL CONSTRAINT DF_PV_Serial DEFAULT 0,
    EmployeeIdAtVerification INT NULL,           -- holder snapshot (auto-displayed)
    StatusUpdatedToId INT NULL,                  -- AssetStatus applied during PV, if any
    Remarks         NVARCHAR(500) NULL,
    CONSTRAINT FK_PV_Cycle  FOREIGN KEY (CycleId)  REFERENCES PhysicalVerificationCycles(Id) ON DELETE CASCADE,
    CONSTRAINT FK_PV_Asset  FOREIGN KEY (AssetId)  REFERENCES Assets(Id),
    CONSTRAINT FK_PV_User   FOREIGN KEY (VerifiedByUserId) REFERENCES Users(Id),
    CONSTRAINT FK_PV_Loc    FOREIGN KEY (LocationId) REFERENCES Locations(Id),
    CONSTRAINT FK_PV_Emp    FOREIGN KEY (EmployeeIdAtVerification) REFERENCES Employees(Id),
    CONSTRAINT FK_PV_Status FOREIGN KEY (StatusUpdatedToId) REFERENCES AssetStatuses(Id),
    CONSTRAINT UQ_PV UNIQUE (CycleId, AssetId),  -- one verification per asset per cycle
    CONSTRAINT CK_PV_Condition CHECK (WorkingCondition IN ('Good','Repair','Scrap','Missing'))
);
CREATE INDEX IX_PV_Asset ON PhysicalVerifications(AssetId);
CREATE INDEX IX_PV_Cycle ON PhysicalVerifications(CycleId, WorkingCondition);

-- SAP S/4HANA integration log: every inbound/outbound sync attempt
CREATE TABLE SapSyncLogs (
    Id              BIGINT IDENTITY PRIMARY KEY,
    EntityType      NVARCHAR(50) NOT NULL,       -- AssetMaster / Assignment / Transfer / PVStatus / Document
    EntityId        INT NULL,                    -- local record id (AssetId, TransferRequestId...)
    SapObjectKey    NVARCHAR(100) NULL,          -- SAP asset number / document key
    Direction       NVARCHAR(10) NOT NULL,       -- Inbound (SAP->app) / Outbound (app->SAP)
    Status          NVARCHAR(20) NOT NULL,       -- Pending / Success / Failed
    Message         NVARCHAR(2000) NULL,         -- error detail / response summary
    SyncedOn        DATETIME2 NOT NULL CONSTRAINT DF_SSL_On DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_SSL_Dir    CHECK (Direction IN ('Inbound','Outbound')),
    CONSTRAINT CK_SSL_Status CHECK (Status IN ('Pending','Success','Failed'))
);
CREATE INDEX IX_SSL_Entity ON SapSyncLogs(EntityType, EntityId);
CREATE INDEX IX_SSL_Failed ON SapSyncLogs(Status, SyncedOn) WHERE Status = 'Failed';



/* ============================================================
   SECTION 6: SERVICE REQUESTS + SUPPORT  (one unified pipeline)
   ============================================================ */

CREATE TABLE RequestCategories (
    Id              INT IDENTITY PRIMARY KEY,
    CategoryName    NVARCHAR(100) NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_ReqCat_Active DEFAULT 1,
    CONSTRAINT UQ_ReqCat_Name UNIQUE (CategoryName)
);

CREATE TABLE RequestSubCategories (
    Id              INT IDENTITY PRIMARY KEY,
    RequestCategoryId INT NOT NULL,
    SubCategoryName NVARCHAR(100) NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_ReqSubCat_Active DEFAULT 1,
    CONSTRAINT FK_ReqSubCat_Cat FOREIGN KEY (RequestCategoryId) REFERENCES RequestCategories(Id) ON DELETE CASCADE,
    CONSTRAINT UQ_ReqSubCat UNIQUE (RequestCategoryId, SubCategoryName)
);

CREATE TABLE RequestStatuses (
    Id              INT IDENTITY PRIMARY KEY,
    StatusName      NVARCHAR(50) NOT NULL,       -- Open, Assigned, InProgress, OnHold, Resolved, Closed, Rejected
    IsClosedState   BIT NOT NULL CONSTRAINT DF_ReqStatus_Closed DEFAULT 0,
    DisplayOrder    INT NOT NULL CONSTRAINT DF_ReqStatus_Order DEFAULT 0,
    CONSTRAINT UQ_ReqStatus_Name UNIQUE (StatusName)
);

CREATE TABLE SupportTeams (
    Id              INT IDENTITY PRIMARY KEY,
    TeamName        NVARCHAR(100) NOT NULL,
    RoleKey         NVARCHAR(50)  NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_SupportTeams_Active DEFAULT 1,
    DisplayOrder    INT NOT NULL CONSTRAINT DF_SupportTeams_Order DEFAULT 0,
    CONSTRAINT UQ_SupportTeams_Name UNIQUE (TeamName)
);

-- BASE request table: support tickets, asset issues, AND new-service requests all flow here.
CREATE TABLE ServiceRequests (
    Id              INT IDENTITY PRIMARY KEY,
    RequestNumber   NVARCHAR(30) NOT NULL,       -- TKT-2026-000123 / SRQ-2026-000045
    RequestKind     NVARCHAR(30) NOT NULL,       -- SupportTicket / AssetIssue / NewService
    RequesterEmployeeId INT NOT NULL,            -- who raised it
    OnBehalfOfEmployeeId INT NULL,               -- raised for someone else (nullable = self)
    AssetId         INT NULL,                    -- real FK; NULL if not asset-specific
    ManualAssetText NVARCHAR(200) NULL,          -- only when asset not in system
    RequestCategoryId    INT NULL,
    RequestSubCategoryId INT NULL,
    Priority        NVARCHAR(20) NOT NULL CONSTRAINT DF_SR_Priority DEFAULT 'Medium',
    RequestStatusId INT NOT NULL,
    LocationId      INT NULL,
    AssignedToUserId INT NULL,
    AssignedTeamId  INT NULL,
    Subject         NVARCHAR(300) NOT NULL,
    Description     NVARCHAR(MAX) NOT NULL,
    TechnicalRemarks NVARCHAR(MAX) NULL,
    ResolutionNotes NVARCHAR(MAX) NULL,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_SR_Created DEFAULT SYSUTCDATETIME(),
    CreatedByUserId INT NOT NULL,
    ModifiedOn      DATETIME2 NULL,
    ResolvedOn      DATETIME2 NULL,
    ClosedOn        DATETIME2 NULL,
    RowVer          ROWVERSION,
    CONSTRAINT UQ_SR_Number UNIQUE (RequestNumber),
    CONSTRAINT FK_SR_Requester FOREIGN KEY (RequesterEmployeeId)  REFERENCES Employees(Id),
    CONSTRAINT FK_SR_OnBehalf  FOREIGN KEY (OnBehalfOfEmployeeId) REFERENCES Employees(Id),
    CONSTRAINT FK_SR_Asset     FOREIGN KEY (AssetId)              REFERENCES Assets(Id),
    CONSTRAINT FK_SR_Category  FOREIGN KEY (RequestCategoryId)    REFERENCES RequestCategories(Id),
    CONSTRAINT FK_SR_SubCat    FOREIGN KEY (RequestSubCategoryId) REFERENCES RequestSubCategories(Id),
    CONSTRAINT FK_SR_Status    FOREIGN KEY (RequestStatusId)      REFERENCES RequestStatuses(Id),
    CONSTRAINT FK_SR_Location  FOREIGN KEY (LocationId)           REFERENCES Locations(Id),
    CONSTRAINT FK_SR_Assignee  FOREIGN KEY (AssignedToUserId)     REFERENCES Users(Id),
    CONSTRAINT FK_SR_Team      FOREIGN KEY (AssignedTeamId)       REFERENCES SupportTeams(Id),
    CONSTRAINT FK_SR_CreatedBy FOREIGN KEY (CreatedByUserId)      REFERENCES Users(Id),
    CONSTRAINT CK_SR_Kind     CHECK (RequestKind IN ('SupportTicket','AssetIssue','NewService')),
    CONSTRAINT CK_SR_Priority CHECK (Priority IN ('Low','Medium','High','Critical'))
);
CREATE INDEX IX_SR_Status   ON ServiceRequests(RequestStatusId);
CREATE INDEX IX_SR_Asset    ON ServiceRequests(AssetId);
CREATE INDEX IX_SR_Assignee ON ServiceRequests(AssignedToUserId);
CREATE INDEX IX_SR_Requester ON ServiceRequests(RequesterEmployeeId);
CREATE INDEX IX_SR_Kind     ON ServiceRequests(RequestKind);

-- Detail extension ONLY for NewService kind (replaces the 45-column god table)
CREATE TABLE NewServiceRequestDetails (
    ServiceRequestId INT PRIMARY KEY,
    ServiceType     NVARCHAR(50)  NULL,
    Organization    NVARCHAR(150) NULL,
    Designation     NVARCHAR(100) NULL,
    RolePosition    NVARCHAR(100) NULL,
    IsBudgeted      BIT NULL,
    EmailRequired   BIT NOT NULL CONSTRAINT DF_NSR_Email DEFAULT 0,
    PreferredEmailId NVARCHAR(256) NULL,
    ErpAccessRequired BIT NOT NULL CONSTRAINT DF_NSR_Erp DEFAULT 0,
    ErpModuleName   NVARCHAR(200) NULL,
    DmsAccessRequired BIT NOT NULL CONSTRAINT DF_NSR_Dms DEFAULT 0,
    DmsPermissionType NVARCHAR(100) NULL,
    VpnRequired     BIT NOT NULL CONSTRAINT DF_NSR_Vpn DEFAULT 0,
    SpecialPermission NVARCHAR(500) NULL,
    Reason          NVARCHAR(1000) NULL,
    CONSTRAINT FK_NSR_Request FOREIGN KEY (ServiceRequestId) REFERENCES ServiceRequests(Id) ON DELETE CASCADE
);

-- Hardware line items: many per request, quantity per item (replaces 6 bit columns + one shared qty)
CREATE TABLE NewServiceRequestItems (
    Id              INT IDENTITY PRIMARY KEY,
    ServiceRequestId INT NOT NULL,
    AssetCategoryId INT NOT NULL,                -- Desktop, Laptop, Workstation, AutoCAD licence...
    Quantity        INT NOT NULL CONSTRAINT DF_NSRI_Qty DEFAULT 1,
    Remarks         NVARCHAR(300) NULL,
    CONSTRAINT FK_NSRI_Request  FOREIGN KEY (ServiceRequestId) REFERENCES ServiceRequests(Id) ON DELETE CASCADE,
    CONSTRAINT FK_NSRI_Category FOREIGN KEY (AssetCategoryId)  REFERENCES AssetCategories(Id),
    CONSTRAINT CK_NSRI_Qty CHECK (Quantity > 0)
);

CREATE TABLE RequestAttachments (
    Id              INT IDENTITY PRIMARY KEY,
    ServiceRequestId INT NOT NULL,
    AttachmentType  NVARCHAR(50)  NOT NULL,      -- Requester / Resolution
    FileName        NVARCHAR(255) NOT NULL,
    FilePath        NVARCHAR(500) NOT NULL,
    ContentType     NVARCHAR(100) NULL,
    FileSize        BIGINT NULL,
    UploadedByUserId INT NOT NULL,
    UploadedOn      DATETIME2 NOT NULL CONSTRAINT DF_ReqAtt_On DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_ReqAtt_Request FOREIGN KEY (ServiceRequestId) REFERENCES ServiceRequests(Id) ON DELETE CASCADE,
    CONSTRAINT FK_ReqAtt_User    FOREIGN KEY (UploadedByUserId) REFERENCES Users(Id)
);

CREATE TABLE RequestHistories (                  -- immutable trail: status + assignee changes
    Id              INT IDENTITY PRIMARY KEY,
    ServiceRequestId INT NOT NULL,
    Action          NVARCHAR(100) NOT NULL,
    OldStatusId     INT NULL,
    NewStatusId     INT NULL,
    OldAssigneeUserId INT NULL,
    NewAssigneeUserId INT NULL,
    Remarks         NVARCHAR(1000) NULL,
    PerformedByUserId INT NOT NULL,
    PerformedOn     DATETIME2 NOT NULL CONSTRAINT DF_ReqHist_On DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_ReqHist_Request FOREIGN KEY (ServiceRequestId) REFERENCES ServiceRequests(Id) ON DELETE CASCADE,
    CONSTRAINT FK_ReqHist_OldSt   FOREIGN KEY (OldStatusId) REFERENCES RequestStatuses(Id),
    CONSTRAINT FK_ReqHist_NewSt   FOREIGN KEY (NewStatusId) REFERENCES RequestStatuses(Id),
    CONSTRAINT FK_ReqHist_User    FOREIGN KEY (PerformedByUserId) REFERENCES Users(Id)
);
CREATE INDEX IX_ReqHist_Request ON RequestHistories(ServiceRequestId);

/* ============================================================
   SECTION 7: UNIFIED ASSET AUDIT / HISTORY
   One event stream + one field-change audit. Replaces
   AssetHistories + AssetActionHistories + AssetAudit.
   ============================================================ */

CREATE TABLE AssetEvents (                       -- every lifecycle event, immutable
    Id              BIGINT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    EventType       NVARCHAR(50) NOT NULL,       -- Created, Allocated, ReturnRequested, Returned,
                                                 -- Shipped, Received, StatusChanged, Repaired,
                                                 -- Scrapped, PhysicallyVerified, ContractLinked...
    EventOn         DATETIME2 NOT NULL CONSTRAINT DF_AE_On DEFAULT SYSUTCDATETIME(),
    -- Snapshots alongside FKs so history survives renames but stays joinable:
    AssetNumberSnapshot NVARCHAR(50)  NOT NULL,
    AssetNameSnapshot   NVARCHAR(200) NOT NULL,
    PerformedByUserId INT NULL,
    PerformedByNameSnapshot NVARCHAR(150) NULL,
    RelatedEmployeeId INT NULL,                  -- assigned-to / returned-by depending on event
    RelatedEmployeeNameSnapshot NVARCHAR(150) NULL,
    LocationId      INT NULL,
    -- Polymorphic links back to the source record of the event:
    AllocationId    INT NULL,
    MovementId      INT NULL,
    ServiceRequestId INT NULL,
    ContractId      INT NULL,
    Remarks         NVARCHAR(1000) NULL,
    CONSTRAINT FK_AE_Asset    FOREIGN KEY (AssetId)     REFERENCES Assets(Id),
    CONSTRAINT FK_AE_User     FOREIGN KEY (PerformedByUserId) REFERENCES Users(Id),
    CONSTRAINT FK_AE_Employee FOREIGN KEY (RelatedEmployeeId) REFERENCES Employees(Id),
    CONSTRAINT FK_AE_Location FOREIGN KEY (LocationId)  REFERENCES Locations(Id),
    CONSTRAINT FK_AE_Alloc    FOREIGN KEY (AllocationId) REFERENCES AssetAllocations(Id),
    CONSTRAINT FK_AE_Move     FOREIGN KEY (MovementId)   REFERENCES AssetMovements(Id),
    CONSTRAINT FK_AE_Request  FOREIGN KEY (ServiceRequestId) REFERENCES ServiceRequests(Id)
);
CREATE INDEX IX_AE_Asset ON AssetEvents(AssetId, EventOn DESC);
CREATE INDEX IX_AE_Type  ON AssetEvents(EventType);

CREATE TABLE AssetFieldAudits (                  -- column-level before/after changes
    Id              BIGINT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    FieldName       NVARCHAR(100) NOT NULL,
    OldValue        NVARCHAR(1000) NULL,
    NewValue        NVARCHAR(1000) NULL,
    ChangedByUserId INT NULL,
    ChangedOn       DATETIME2 NOT NULL CONSTRAINT DF_AFA_On DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_AFA_Asset FOREIGN KEY (AssetId) REFERENCES Assets(Id) ON DELETE CASCADE,
    CONSTRAINT FK_AFA_User  FOREIGN KEY (ChangedByUserId) REFERENCES Users(Id)
);
CREATE INDEX IX_AFA_Asset ON AssetFieldAudits(AssetId, ChangedOn DESC);

/* ============================================================
   SECTION 8: CONTRACTS & AMC  (kept, tightened, vendor FK)
   ============================================================ */

CREATE TABLE ContractTypes (
    Id              INT IDENTITY PRIMARY KEY,
    TypeName        NVARCHAR(100) NOT NULL,      -- AMC, License, Lease, Support
    CONSTRAINT UQ_ContractTypes UNIQUE (TypeName)
);

CREATE TABLE Contracts (
    Id              INT IDENTITY PRIMARY KEY,
    ContractNumber  NVARCHAR(30)  NOT NULL,
    ContractName    NVARCHAR(200) NOT NULL,
    AssetCategoryId INT NOT NULL,
    ContractTypeId  INT NOT NULL,
    VendorId        INT NULL,
    SoftwareName    NVARCHAR(200) NULL,
    LicenseKeyEncrypted VARBINARY(1024) NULL,    -- encrypted at rest
    PONumber        NVARCHAR(100) NULL,
    PODate          DATE NULL,
    InvoiceNumber   NVARCHAR(100) NULL,
    InvoiceDate     DATE NULL,
    AgreementNumber NVARCHAR(100) NULL,
    AgreementDate   DATE NULL,
    StartDate       DATE NULL,
    EndDate         DATE NULL,
    Cost            DECIMAL(18,2) NOT NULL CONSTRAINT DF_Contracts_Cost DEFAULT 0,
    AutoRenew       BIT NOT NULL CONSTRAINT DF_Contracts_AutoRenew DEFAULT 0,
    IsReminderEnabled BIT NOT NULL CONSTRAINT DF_Contracts_Reminder DEFAULT 1,
    RenewalCount    INT NOT NULL CONSTRAINT DF_Contracts_Renewals DEFAULT 0,
    Remarks         NVARCHAR(500) NULL,
    IsDeleted       BIT NOT NULL CONSTRAINT DF_Contracts_Deleted DEFAULT 0,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_Contracts_Created DEFAULT SYSUTCDATETIME(),
    CreatedBy       NVARCHAR(100) NULL,
    ModifiedOn      DATETIME2 NULL,
    ModifiedBy      NVARCHAR(100) NULL,
    RowVer          ROWVERSION,
    CONSTRAINT UQ_Contracts_Number UNIQUE (ContractNumber),
    CONSTRAINT FK_Contracts_Category FOREIGN KEY (AssetCategoryId) REFERENCES AssetCategories(Id),
    CONSTRAINT FK_Contracts_Type     FOREIGN KEY (ContractTypeId)  REFERENCES ContractTypes(Id),
    CONSTRAINT FK_Contracts_Vendor   FOREIGN KEY (VendorId)        REFERENCES Vendors(Id),
    CONSTRAINT CK_Contracts_Dates CHECK (EndDate IS NULL OR StartDate IS NULL OR EndDate >= StartDate)
);
CREATE INDEX IX_Contracts_EndDate ON Contracts(EndDate) WHERE IsDeleted = 0;

CREATE TABLE ContractAssets (
    Id              INT IDENTITY PRIMARY KEY,
    ContractId      INT NOT NULL,
    AssetId         INT NOT NULL,
    CONSTRAINT FK_CA_Contract FOREIGN KEY (ContractId) REFERENCES Contracts(Id) ON DELETE CASCADE,
    CONSTRAINT FK_CA_Asset    FOREIGN KEY (AssetId)    REFERENCES Assets(Id),
    CONSTRAINT UQ_CA UNIQUE (ContractId, AssetId)      -- no duplicate links
);

CREATE TABLE ContractDocuments (
    Id              INT IDENTITY PRIMARY KEY,
    ContractId      INT NOT NULL,
    FileName        NVARCHAR(255) NOT NULL,
    StoredFileName  NVARCHAR(255) NOT NULL,
    ContentType     NVARCHAR(100) NULL,
    FileSize        BIGINT NOT NULL,
    DocumentType    NVARCHAR(50)  NOT NULL,
    UploadedOn      DATETIME2 NOT NULL CONSTRAINT DF_CD_On DEFAULT SYSUTCDATETIME(),
    UploadedBy      NVARCHAR(100) NOT NULL,
    CONSTRAINT FK_CD_Contract FOREIGN KEY (ContractId) REFERENCES Contracts(Id) ON DELETE CASCADE
);

CREATE TABLE ContractReminderSettings (
    Id              INT IDENTITY PRIMARY KEY,
    ReminderDays    INT NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_CRS_Active DEFAULT 1,
    CONSTRAINT UQ_CRS_Days UNIQUE (ReminderDays)
);

CREATE TABLE ContractReminderLogs (              -- merges ContractEmailLogs + ContractReminderLogs
    Id              INT IDENTITY PRIMARY KEY,
    ContractId      INT NOT NULL,
    ReminderDays    INT NOT NULL,
    SentTo          NVARCHAR(500) NOT NULL,
    SentOn          DATETIME2 NOT NULL CONSTRAINT DF_CRL_On DEFAULT SYSUTCDATETIME(),
    Status          NVARCHAR(30) NOT NULL,       -- Sent / Failed
    Remarks         NVARCHAR(500) NULL,
    CONSTRAINT FK_CRL_Contract FOREIGN KEY (ContractId) REFERENCES Contracts(Id) ON DELETE CASCADE
);

/* ============================================================
   SECTION 9: APPLICATION ACCESS, NOTIFICATIONS, EMAIL, UI
   ============================================================ */

CREATE TABLE Applications (
    Id              INT IDENTITY PRIMARY KEY,
    ApplicationName NVARCHAR(150) NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_Applications_Active DEFAULT 1,
    CONSTRAINT UQ_Applications_Name UNIQUE (ApplicationName)
);

CREATE TABLE EmployeeApplications (
    Id              INT IDENTITY PRIMARY KEY,
    EmployeeId      INT NOT NULL,                -- real FK, not a string user id
    ApplicationId   INT NOT NULL,
    ApplicationLoginId NVARCHAR(150) NULL,
    GrantedOn       DATETIME2 NOT NULL CONSTRAINT DF_EmpApp_On DEFAULT SYSUTCDATETIME(),
    GrantedByUserId INT NULL,
    RevokedOn       DATETIME2 NULL,              -- track revocation, don't delete
    CONSTRAINT FK_EmpApp_Employee FOREIGN KEY (EmployeeId)    REFERENCES Employees(Id),
    CONSTRAINT FK_EmpApp_App      FOREIGN KEY (ApplicationId) REFERENCES Applications(Id),
    CONSTRAINT FK_EmpApp_By       FOREIGN KEY (GrantedByUserId) REFERENCES Users(Id)
);
CREATE UNIQUE INDEX UX_EmpApp_ActiveGrant ON EmployeeApplications(EmployeeId, ApplicationId)
    WHERE RevokedOn IS NULL;                     -- one active grant per app per employee

CREATE TABLE Notifications (
    Id              INT IDENTITY PRIMARY KEY,
    UserId          INT NOT NULL,
    Title           NVARCHAR(200) NOT NULL,
    Message         NVARCHAR(1000) NOT NULL,
    LinkUrl         NVARCHAR(500) NULL,
    IsRead          BIT NOT NULL CONSTRAINT DF_Notif_Read DEFAULT 0,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_Notif_On DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_Notif_User FOREIGN KEY (UserId) REFERENCES Users(Id) ON DELETE CASCADE
);
CREATE INDEX IX_Notif_UserUnread ON Notifications(UserId, IsRead) INCLUDE (CreatedOn);

CREATE TABLE EmailSettings (
    Id              INT IDENTITY PRIMARY KEY,
    EmailCode       NVARCHAR(50)  NOT NULL,
    EmailName       NVARCHAR(100) NOT NULL,
    FromEmail       NVARCHAR(256) NOT NULL,
    FromName        NVARCHAR(150) NOT NULL,
    SMTPHost        NVARCHAR(200) NOT NULL,
    SMTPPort        INT NOT NULL,
    SMTPUsername    NVARCHAR(200) NOT NULL,
    SMTPPasswordEncrypted VARBINARY(512) NOT NULL,   -- encrypted, never plaintext
    EnableSSL       BIT NOT NULL CONSTRAINT DF_Email_SSL DEFAULT 1,
    IsDefault       BIT NOT NULL CONSTRAINT DF_Email_Default DEFAULT 0,
    IsActive        BIT NOT NULL CONSTRAINT DF_Email_Active DEFAULT 1,
    Description     NVARCHAR(500) NULL,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_Email_On DEFAULT SYSUTCDATETIME(),
    ModifiedOn      DATETIME2 NULL,
    CONSTRAINT UQ_Email_Code UNIQUE (EmailCode)
);

CREATE TABLE ServiceTemplates (                  -- UI dashboard tiles (unchanged concept)
    Id              INT IDENTITY PRIMARY KEY,
    Title           NVARCHAR(150) NOT NULL,
    ButtonText      NVARCHAR(50)  NOT NULL,
    Description     NVARCHAR(500) NOT NULL,
    IconClass       NVARCHAR(100) NOT NULL,
    ColorClass      NVARCHAR(100) NOT NULL,
    RouteUrl        NVARCHAR(300) NOT NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_ST_Active DEFAULT 1,
    DisplayOrder    INT NOT NULL CONSTRAINT DF_ST_Order DEFAULT 0
);

/* ============================================================
   SECTION 9B: DISCOVERY AGENT & DEVICE MONITORING
   Populated by AssetDiscoveryAgent (.NET Worker Service running
   on each laptop/PC). Inventory = daily full scan; heartbeat =
   every few minutes.
   ============================================================ */

-- API keys issued to agents (one per org/rollout batch). Store HASH only.
CREATE TABLE AgentApiKeys (
    Id              INT IDENTITY PRIMARY KEY,
    KeyName         NVARCHAR(100) NOT NULL,      -- 'HO Rollout 2026', 'Chennai Branch'
    KeyHash         NVARCHAR(500) NOT NULL,      -- SHA-256/PBKDF2 of the key; never the raw key
    KeyPrefix       NVARCHAR(12)  NOT NULL,      -- first chars, shown in admin UI for identification
    IsActive        BIT NOT NULL CONSTRAINT DF_AAK_Active DEFAULT 1,
    ExpiresOn       DATETIME2 NULL,
    LastUsedOn      DATETIME2 NULL,
    CreatedOn       DATETIME2 NOT NULL CONSTRAINT DF_AAK_On DEFAULT SYSUTCDATETIME(),
    CreatedByUserId INT NULL,
    CONSTRAINT UQ_AAK_Name UNIQUE (KeyName),
    CONSTRAINT FK_AAK_User FOREIGN KEY (CreatedByUserId) REFERENCES Users(Id)
);

-- Live health / last-seen state. One row per asset, overwritten each heartbeat.
CREATE TABLE AssetHealth (
    AssetId         INT PRIMARY KEY,
    LastSeenOn      DATETIME2 NOT NULL,
    LoggedInUser    NVARCHAR(150) NULL,
    CpuUsagePercent DECIMAL(5,1) NULL,
    MemoryUsagePercent DECIMAL(5,1) NULL,
    MemoryUsedGB    DECIMAL(8,2) NULL,
    MemoryTotalGB   DECIMAL(8,2) NULL,
    LowestDiskFreePercent DECIMAL(5,1) NULL,     -- worst drive; drives disk-space alerts
    UptimeHours     DECIMAL(8,1) NULL,
    AgentVersion    NVARCHAR(20)  NULL,
    LastInventoryOn DATETIME2 NULL,              -- last full scan received
    CONSTRAINT FK_AH_Asset FOREIGN KEY (AssetId) REFERENCES Assets(Id) ON DELETE CASCADE
);
CREATE INDEX IX_AH_LastSeen ON AssetHealth(LastSeenOn);

-- Optional metrics history for trend charts. Keep ~90 days, purge by job.
CREATE TABLE AssetHealthHistory (
    Id              BIGINT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    CapturedOn      DATETIME2 NOT NULL CONSTRAINT DF_AHH_On DEFAULT SYSUTCDATETIME(),
    CpuUsagePercent DECIMAL(5,1) NULL,
    MemoryUsagePercent DECIMAL(5,1) NULL,
    LowestDiskFreePercent DECIMAL(5,1) NULL,
    CONSTRAINT FK_AHH_Asset FOREIGN KEY (AssetId) REFERENCES Assets(Id) ON DELETE CASCADE
);
CREATE INDEX IX_AHH_Asset ON AssetHealthHistory(AssetId, CapturedOn DESC);

-- Installed software inventory per asset (from registry Uninstall keys).
CREATE TABLE AssetInstalledSoftware (
    Id              INT IDENTITY PRIMARY KEY,
    AssetId         INT NOT NULL,
    Name            NVARCHAR(300) NOT NULL,
    Version         NVARCHAR(100) NULL,
    Publisher       NVARCHAR(200) NULL,
    InstallDateText NVARCHAR(20)  NULL,          -- raw registry value (YYYYMMDD), parse app-side
    FirstSeenOn     DATETIME2 NOT NULL CONSTRAINT DF_AIS_First DEFAULT SYSUTCDATETIME(),
    LastSeenOn      DATETIME2 NOT NULL CONSTRAINT DF_AIS_Last  DEFAULT SYSUTCDATETIME(),
    IsRemoved       BIT NOT NULL CONSTRAINT DF_AIS_Removed DEFAULT 0,  -- absent from latest scan
    CONSTRAINT FK_AIS_Asset FOREIGN KEY (AssetId) REFERENCES Assets(Id) ON DELETE CASCADE,
    CONSTRAINT UQ_AIS UNIQUE (AssetId, Name, Version)   -- upsert target
);
CREATE INDEX IX_AIS_Asset ON AssetInstalledSoftware(AssetId) WHERE IsRemoved = 0;
CREATE INDEX IX_AIS_Name  ON AssetInstalledSoftware(Name);

-- Software licence compliance: flag unauthorised / paid software found by the agent.
CREATE TABLE SoftwareCatalog (
    Id              INT IDENTITY PRIMARY KEY,
    SoftwareName    NVARCHAR(300) NOT NULL,      -- match pattern against AssetInstalledSoftware.Name
    Category        NVARCHAR(50)  NOT NULL,      -- Approved / Paid / Blacklisted / Unknown
    RequiresLicense BIT NOT NULL CONSTRAINT DF_SC_License DEFAULT 0,
    LicensedSeats   INT NULL,
    ContractId      INT NULL,                    -- link to the licence contract
    Notes           NVARCHAR(500) NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_SC_Active DEFAULT 1,
    CONSTRAINT UQ_SC_Name UNIQUE (SoftwareName),
    CONSTRAINT FK_SC_Contract FOREIGN KEY (ContractId) REFERENCES Contracts(Id),
    CONSTRAINT CK_SC_Category CHECK (Category IN ('Approved','Paid','Blacklisted','Unknown'))
);

-- Agent reported a machine whose serial/hostname matches no registered asset.
-- Admin reviews and either links it to an existing asset or registers it.
CREATE TABLE DiscoveredDevices (
    Id              INT IDENTITY PRIMARY KEY,
    Hostname        NVARCHAR(100) NOT NULL,
    BiosSerialNumber NVARCHAR(100) NULL,
    Manufacturer    NVARCHAR(100) NULL,
    Model           NVARCHAR(100) NULL,
    SystemType      NVARCHAR(20)  NULL,          -- Laptop / Desktop / Server
    LoggedInUser    NVARCHAR(150) NULL,
    RawPayload      NVARCHAR(MAX) NULL,          -- full JSON snapshot for review
    FirstSeenOn     DATETIME2 NOT NULL CONSTRAINT DF_DD_First DEFAULT SYSUTCDATETIME(),
    LastSeenOn      DATETIME2 NOT NULL CONSTRAINT DF_DD_Last  DEFAULT SYSUTCDATETIME(),
    Status          NVARCHAR(20) NOT NULL CONSTRAINT DF_DD_Status DEFAULT 'Pending',
    ReviewedByUserId INT NULL,
    ReviewedOn      DATETIME2 NULL,
    LinkedAssetId   INT NULL,                    -- set when admin links/registers it
    CONSTRAINT UQ_DD_Serial UNIQUE (Hostname, BiosSerialNumber),
    CONSTRAINT FK_DD_User  FOREIGN KEY (ReviewedByUserId) REFERENCES Users(Id),
    CONSTRAINT FK_DD_Asset FOREIGN KEY (LinkedAssetId) REFERENCES Assets(Id),
    CONSTRAINT CK_DD_Status CHECK (Status IN ('Pending','Linked','Registered','Ignored'))
);
CREATE INDEX IX_DD_Status ON DiscoveredDevices(Status);

/* ============================================================
   SECTION 10: REPORTING VIEWS  (ageing + dashboards)
   ============================================================ */
GO
CREATE VIEW vw_AssetAgeing AS
SELECT  a.Id, a.AssetNumber, a.AssetName,
        c.CategoryName, s.StatusName,
        l.LocationName, e.FullName AS CurrentHolder,
        a.AcquisitionDate,
        a.AgeInDays,
        a.AgeInDays / 365 AS AgeInYears,
        CASE WHEN a.AgeInDays IS NULL      THEN 'Unknown'
             WHEN a.AgeInDays < 365        THEN '< 1 year'
             WHEN a.AgeInDays < 365 * 3    THEN '1-3 years'
             WHEN a.AgeInDays < 365 * 5    THEN '3-5 years'
             ELSE '5+ years (review for replacement)' END AS AgeBand,
        p.WarrantyEndDate,
        CASE WHEN p.WarrantyEndDate >= CAST(GETUTCDATE() AS DATE) THEN 1 ELSE 0 END AS IsUnderWarranty
FROM Assets a
JOIN AssetCategories c ON c.Id = a.AssetCategoryId
JOIN AssetStatuses  s ON s.Id = a.AssetStatusId
LEFT JOIN Locations l ON l.Id = a.CurrentLocationId
LEFT JOIN Employees e ON e.Id = a.CurrentEmployeeId
LEFT JOIN AssetPurchaseDetails p ON p.AssetId = a.Id
WHERE a.IsDeleted = 0;
GO
CREATE VIEW vw_ActiveAllocations AS
SELECT  al.Id AS AllocationId, a.AssetNumber, a.AssetName,
        e.EmployeeCode, e.FullName, d.DepartmentName, l.LocationName,
        al.AllocatedOn, al.ReturnRequestedOn, al.AllocationStatus
FROM AssetAllocations al
JOIN Assets a    ON a.Id = al.AssetId
JOIN Employees e ON e.Id = al.EmployeeId
LEFT JOIN Departments d ON d.Id = e.DepartmentId
LEFT JOIN Locations   l ON l.Id = e.LocationId
WHERE al.ReturnedOn IS NULL;
GO
CREATE VIEW vw_OpenRequests AS
SELECT  sr.Id, sr.RequestNumber, sr.RequestKind, sr.Subject, sr.Priority,
        st.StatusName, e.FullName AS Requester, a.AssetNumber,
        u.Username AS AssignedTo, sr.CreatedOn,
        DATEDIFF(HOUR, sr.CreatedOn, SYSUTCDATETIME()) AS AgeHours
FROM ServiceRequests sr
JOIN RequestStatuses st ON st.Id = sr.RequestStatusId
JOIN Employees e ON e.Id = sr.RequesterEmployeeId
LEFT JOIN Assets a ON a.Id = sr.AssetId
LEFT JOIN Users  u ON u.Id = sr.AssignedToUserId
WHERE st.IsClosedState = 0;
GO
CREATE VIEW vw_AssetCustomValues AS              -- readable custom fields per asset
SELECT  a.Id AS AssetId, a.AssetNumber, a.AssetName,
        c.CategoryName,
        d.DisplayName AS FieldName, d.FieldType,
        COALESCE(o.OptionValue,
                 CONVERT(NVARCHAR(50), v.ValueNumber),
                 CONVERT(NVARCHAR(20), v.ValueDate, 23),
                 v.Value) AS FieldValue,
        d.DisplayOrder
FROM AssetCustomValues v
JOIN Assets a ON a.Id = v.AssetId
JOIN CustomFieldDefinitions d ON d.Id = v.FieldDefinitionId
JOIN AssetCategories c ON c.Id = d.AssetCategoryId
LEFT JOIN CustomFieldOptions o ON o.Id = v.OptionId
WHERE a.IsDeleted = 0 AND d.IsActive = 1;
GO
-- EXCEPTION: assets not yet verified in the active PV cycle
CREATE VIEW vw_PV_PendingAssets AS
SELECT  c.Id AS CycleId, c.CycleName,
        a.Id AS AssetId, a.AssetNumber, a.AssetName,
        l.LocationName, e.FullName AS CurrentHolder
FROM PhysicalVerificationCycles c
CROSS JOIN Assets a
LEFT JOIN PhysicalVerifications pv ON pv.CycleId = c.Id AND pv.AssetId = a.Id
LEFT JOIN Locations l ON l.Id = a.CurrentLocationId
LEFT JOIN Employees e ON e.Id = a.CurrentEmployeeId
WHERE c.Status = 'Active' AND a.IsDeleted = 0 AND pv.Id IS NULL;
GO
-- EXCEPTION: active assets with no employee mapping
CREATE VIEW vw_UnmappedAssets AS
SELECT  a.Id, a.AssetNumber, a.AssetName, s.StatusName, l.LocationName, cc.CostCenterCode
FROM Assets a
JOIN AssetStatuses s ON s.Id = a.AssetStatusId
LEFT JOIN Locations l ON l.Id = a.CurrentLocationId
LEFT JOIN CostCenters cc ON cc.Id = a.CostCenterId
WHERE a.IsDeleted = 0 AND s.IsTerminal = 0 AND a.CurrentEmployeeId IS NULL;
GO
-- EXCEPTION: warranty / calibration / AMC expiring within 60 days (or expired)
CREATE VIEW vw_ExpiryDue AS
SELECT 'Warranty' AS ExpiryType, a.Id AS AssetId, a.AssetNumber, a.AssetName,
       p.WarrantyEndDate AS DueDate
FROM Assets a JOIN AssetPurchaseDetails p ON p.AssetId = a.Id
WHERE a.IsDeleted = 0 AND p.WarrantyEndDate <= DATEADD(DAY, 60, CAST(GETUTCDATE() AS DATE))
UNION ALL
SELECT 'Calibration', a.Id, a.AssetNumber, a.AssetName, a.CalibrationEndDate
FROM Assets a
WHERE a.IsDeleted = 0 AND a.CalibrationEndDate <= DATEADD(DAY, 60, CAST(GETUTCDATE() AS DATE))
UNION ALL
SELECT 'AMC/Contract', NULL, ct.ContractNumber, ct.ContractName, ct.EndDate
FROM Contracts ct
WHERE ct.IsDeleted = 0 AND ct.EndDate <= DATEADD(DAY, 60, CAST(GETUTCDATE() AS DATE));
GO
-- Asset value by location / department / cost center
CREATE VIEW vw_AssetValue AS
SELECT  l.LocationName, d.DepartmentName, cc.CostCenterCode,
        COUNT(*) AS AssetCount,
        SUM(COALESCE(p.PurchaseCost, 0)) AS TotalValue
FROM Assets a
LEFT JOIN AssetPurchaseDetails p ON p.AssetId = a.Id
LEFT JOIN Locations l ON l.Id = a.CurrentLocationId
LEFT JOIN Employees e ON e.Id = a.CurrentEmployeeId
LEFT JOIN Departments d ON d.Id = e.DepartmentId
LEFT JOIN CostCenters cc ON cc.Id = a.CostCenterId
WHERE a.IsDeleted = 0
GROUP BY l.LocationName, d.DepartmentName, cc.CostCenterCode;
GO
-- AGENT: machines not reporting in (possible missing/offline device)
CREATE VIEW vw_StaleAgents AS
SELECT  a.Id AS AssetId, a.AssetNumber, a.AssetName, a.Hostname,
        e.FullName AS CurrentHolder, l.LocationName,
        h.LastSeenOn, h.LoggedInUser,
        DATEDIFF(DAY, h.LastSeenOn, SYSUTCDATETIME()) AS DaysSinceLastSeen
FROM Assets a
JOIN AssetHealth h ON h.AssetId = a.Id
LEFT JOIN Employees e ON e.Id = a.CurrentEmployeeId
LEFT JOIN Locations l ON l.Id = a.CurrentLocationId
WHERE a.IsDeleted = 0
  AND h.LastSeenOn < DATEADD(DAY, -7, SYSUTCDATETIME());
GO
-- AGENT: device health alerts (low disk, high memory pressure, never rebooted)
CREATE VIEW vw_DeviceHealthAlerts AS
SELECT  a.Id AS AssetId, a.AssetNumber, a.AssetName, a.Hostname,
        e.FullName AS CurrentHolder,
        h.CpuUsagePercent, h.MemoryUsagePercent, h.LowestDiskFreePercent, h.UptimeHours,
        CASE WHEN h.LowestDiskFreePercent < 10 THEN 'Critical: disk almost full'
             WHEN h.LowestDiskFreePercent < 20 THEN 'Warning: low disk space'
             WHEN h.MemoryUsagePercent  > 90 THEN 'Warning: high memory usage'
             WHEN h.UptimeHours > 720        THEN 'Info: not rebooted in 30+ days'
             ELSE 'OK' END AS AlertMessage
FROM Assets a
JOIN AssetHealth h ON h.AssetId = a.Id
LEFT JOIN Employees e ON e.Id = a.CurrentEmployeeId
WHERE a.IsDeleted = 0
  AND (h.LowestDiskFreePercent < 20 OR h.MemoryUsagePercent > 90 OR h.UptimeHours > 720);
GO
-- AGENT: software licence compliance (installs vs licensed seats)
CREATE VIEW vw_SoftwareCompliance AS
SELECT  sc.SoftwareName, sc.Category, sc.RequiresLicense, sc.LicensedSeats,
        COUNT(DISTINCT s.AssetId) AS InstalledCount,
        CASE WHEN sc.Category = 'Blacklisted' THEN 'Unauthorised software installed'
             WHEN sc.RequiresLicense = 1 AND sc.LicensedSeats IS NOT NULL
                  AND COUNT(DISTINCT s.AssetId) > sc.LicensedSeats THEN 'Over-deployed: licence breach'
             ELSE 'Compliant' END AS ComplianceStatus
FROM SoftwareCatalog sc
LEFT JOIN AssetInstalledSoftware s
       ON s.Name LIKE sc.SoftwareName + '%' AND s.IsRemoved = 0
WHERE sc.IsActive = 1
GROUP BY sc.SoftwareName, sc.Category, sc.RequiresLicense, sc.LicensedSeats;
GO
-- Management dashboard counters
CREATE VIEW vw_DashboardSummary AS
SELECT
  (SELECT COUNT(*) FROM Assets WHERE IsDeleted = 0) AS TotalAssets,
  (SELECT COUNT(DISTINCT pv.AssetId)
     FROM PhysicalVerifications pv
     JOIN PhysicalVerificationCycles c ON c.Id = pv.CycleId AND c.Status = 'Active') AS VerifiedAssets,
  (SELECT COUNT(*) FROM vw_PV_PendingAssets) AS PendingVerification,
  (SELECT COUNT(*) FROM PhysicalVerifications pv
     JOIN PhysicalVerificationCycles c ON c.Id = pv.CycleId AND c.Status = 'Active'
     WHERE pv.WorkingCondition = 'Missing') AS MissingAssets,
  (SELECT COUNT(*) FROM Assets WHERE IsDeleted = 0 AND CurrentEmployeeId IS NOT NULL) AS EmployeeMappedAssets,
  (SELECT COUNT(*) FROM vw_UnmappedAssets) AS UnmappedAssets,
  (SELECT COUNT(*) FROM Assets a JOIN AssetStatuses s ON s.Id = a.AssetStatusId
     WHERE a.IsDeleted = 0 AND s.StatusName = 'Under Repair') AS AssetsUnderRepair,
  (SELECT COUNT(*) FROM Assets a JOIN AssetStatuses s ON s.Id = a.AssetStatusId
     WHERE s.IsTerminal = 1) AS DisposedAssets,
  (SELECT COUNT(*) FROM AssetHealth
     WHERE LastSeenOn >= DATEADD(DAY, -1, SYSUTCDATETIME())) AS AgentsReportingToday,
  (SELECT COUNT(*) FROM vw_StaleAgents) AS StaleAgents,
  (SELECT COUNT(*) FROM DiscoveredDevices WHERE Status = 'Pending') AS UnregisteredDevices;
GO

/* ============================================================
   SECTION 11: SEED DATA  (lookups so the app works immediately)
   ============================================================ */

INSERT INTO Roles (RoleName) VALUES
('SuperAdmin'), ('BranchAdmin'), ('Technician'), ('Employee');

INSERT INTO AssetStatuses (StatusName, IsTerminal, DisplayOrder) VALUES
('In Stock', 0, 1), ('Allocated', 0, 2), ('In Transit', 0, 3),
('Under Repair', 0, 4), ('Awaiting Disposal', 0, 5),
('Scrapped', 1, 6), ('Lost', 1, 7), ('Missing', 0, 8);   -- Missing is recoverable, not terminal

INSERT INTO AssetCategories (CategoryName) VALUES
('Desktop'), ('Laptop'), ('Tab Laptop'), ('Workstation'),
('Monitor'), ('Printer'), ('Server'), ('Network Device'),
('Mobile Device'), ('Software License');

INSERT INTO RequestStatuses (StatusName, IsClosedState, DisplayOrder) VALUES
('Open', 0, 1), ('Assigned', 0, 2), ('In Progress', 0, 3),
('On Hold', 0, 4), ('Resolved', 0, 5), ('Closed', 1, 6), ('Rejected', 1, 7);

INSERT INTO RequestCategories (CategoryName) VALUES
('Hardware Issue'), ('Software Issue'), ('Network Issue'),
('Access Request'), ('New Asset Request'), ('Other');

INSERT INTO ContractTypes (TypeName) VALUES
('AMC'), ('Software License'), ('Lease'), ('Support Contract'), ('Warranty Extension');

INSERT INTO ContractReminderSettings (ReminderDays) VALUES (60), (30), (15), (7);

INSERT INTO SupportTeams (TeamName, RoleKey, DisplayOrder) VALUES
('IT Helpdesk', 'helpdesk', 1), ('Network Team', 'network', 2), ('ERP Team', 'erp', 3);

-- Default head office location (edit to your real branches)
INSERT INTO Locations (LocationCode, LocationName, IsHeadOffice) VALUES
('HO', 'Head Office', 1);
GO

-- Example custom field definitions per category
INSERT INTO CustomFieldDefinitions (FieldName, DisplayName, FieldType, AssetCategoryId, IsRequired, MinValue, MaxValue, DisplayOrder)
SELECT 'cpu',            'CPU',            'Text',       Id, 0, NULL, NULL, 1 FROM AssetCategories WHERE CategoryName = 'Laptop'
UNION ALL
SELECT 'ram_gb',         'RAM (GB)',       'Number',     Id, 0, 1,    1024, 2 FROM AssetCategories WHERE CategoryName = 'Laptop'
UNION ALL
SELECT 'gpu',            'GPU',            'Text',       Id, 0, NULL, NULL, 3 FROM AssetCategories WHERE CategoryName = 'Laptop'
UNION ALL
SELECT 'battery_health', 'Battery Health', 'Percentage', Id, 0, 0,    100,  4 FROM AssetCategories WHERE CategoryName = 'Laptop'
UNION ALL
SELECT 'battery_type',   'Battery Type',   'Dropdown',   Id, 0, NULL, NULL, 5 FROM AssetCategories WHERE CategoryName = 'Laptop'
UNION ALL
SELECT 'toner_type',     'Toner Type',     'Dropdown',   Id, 0, NULL, NULL, 1 FROM AssetCategories WHERE CategoryName = 'Printer'
UNION ALL
SELECT 'rack_unit',      'Rack Unit',      'Number',     Id, 0, 1,    48,   1 FROM AssetCategories WHERE CategoryName = 'Server';
GO

-- Dropdown options for Battery Type
INSERT INTO CustomFieldOptions (FieldDefinitionId, OptionValue, DisplayOrder)
SELECT Id, 'Li-Ion', 1     FROM CustomFieldDefinitions WHERE FieldName = 'battery_type'
UNION ALL
SELECT Id, 'Li-Polymer', 2 FROM CustomFieldDefinitions WHERE FieldName = 'battery_type'
UNION ALL
SELECT Id, 'NiMH', 3       FROM CustomFieldDefinitions WHERE FieldName = 'battery_type';
GO

/* ============================================================
   DONE. Next steps:
   1. Add your real Locations, Departments, Vendors.
   2. Create the first SuperAdmin user (hash the password in the
      app - do NOT insert a plaintext password here).
   3. Point your EF Core connection string at AssetManagement.
      For EF Core code-first, scaffold or map entities to match;
      mark RowVer columns with .IsRowVersion() and the computed
      columns (AgeInDays, AllocationStatus) with
      .HasComputedColumnSql(...).
   ============================================================ */
