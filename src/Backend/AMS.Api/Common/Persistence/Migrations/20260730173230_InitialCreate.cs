using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Api.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Organization");

            migrationBuilder.EnsureSchema(
                name: "Assets");

            migrationBuilder.EnsureSchema(
                name: "Allocations");

            migrationBuilder.EnsureSchema(
                name: "Audit");

            migrationBuilder.EnsureSchema(
                name: "Movements");

            migrationBuilder.EnsureSchema(
                name: "Transfers");

            migrationBuilder.EnsureSchema(
                name: "Identity");

            migrationBuilder.EnsureSchema(
                name: "Contracts");

            migrationBuilder.EnsureSchema(
                name: "Notifications");

            migrationBuilder.EnsureSchema(
                name: "ServiceDesk");

            migrationBuilder.EnsureSchema(
                name: "Verification");

            migrationBuilder.CreateSequence(
                name: "RequestNumberSequence",
                schema: "ServiceDesk");

            migrationBuilder.CreateTable(
                name: "Application",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApplicationName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Application", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AssetAllocation",
                schema: "Allocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    LocationId = table.Column<int>(type: "int", nullable: true),
                    AllocatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpectedReturnDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnRequestedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReceivedByUserId = table.Column<int>(type: "int", nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetAllocation", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AssetAllocationApproval",
                schema: "Allocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    LocationId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: false),
                    RequestedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedByUserId = table.Column<int>(type: "int", nullable: true),
                    DecidedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionRemarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    AllocationId = table.Column<int>(type: "int", nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetAllocationApproval", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AssetCategory",
                schema: "Assets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CategoryName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ParentCategoryId = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetCategory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssetCategory_AssetCategory_ParentCategoryId",
                        column: x => x.ParentCategoryId,
                        principalSchema: "Assets",
                        principalTable: "AssetCategory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssetFieldAudit",
                schema: "Audit",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EntityName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EntityId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AssetId = table.Column<int>(type: "int", nullable: true),
                    FieldName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    OldValue = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    NewValue = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    ChangedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetFieldAudit", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AssetMovement",
                schema: "Movements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    MovementType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FromLocationId = table.Column<int>(type: "int", nullable: false),
                    ToLocationId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CourierName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TrackingNumber = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    ChallanNumber = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    DocumentPath = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    ShippedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReceivedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReceivedByUserId = table.Column<int>(type: "int", nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetMovement", x => x.Id);
                    table.CheckConstraint("CK_AssetMovement_DifferentBranches", "[FromLocationId] <> [ToLocationId]");
                });

            migrationBuilder.CreateTable(
                name: "AssetStatus",
                schema: "Assets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StatusName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsTerminal = table.Column<bool>(type: "bit", nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetStatus", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AssetTransferRequest",
                schema: "Transfers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    TransferType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FromEmployeeId = table.Column<int>(type: "int", nullable: true),
                    ToEmployeeId = table.Column<int>(type: "int", nullable: true),
                    FromDepartmentId = table.Column<int>(type: "int", nullable: true),
                    ToDepartmentId = table.Column<int>(type: "int", nullable: true),
                    FromLocationId = table.Column<int>(type: "int", nullable: true),
                    ToLocationId = table.Column<int>(type: "int", nullable: true),
                    FromCostCenter = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    ToCostCenter = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: false),
                    RequestedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ApprovedByUserId = table.Column<int>(type: "int", nullable: true),
                    ApprovedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    MovementId = table.Column<int>(type: "int", nullable: true),
                    SapSyncStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetTransferRequest", x => x.Id);
                    table.CheckConstraint("CK_AssetTransferRequest_TypePair", "([TransferType] = 'Employee'   AND [ToEmployeeId]   IS NOT NULL) OR\n([TransferType] = 'Department' AND [ToDepartmentId] IS NOT NULL) OR\n([TransferType] = 'Branch'     AND [ToLocationId]   IS NOT NULL) OR\n([TransferType] = 'CostCenter' AND [ToCostCenter]   IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "Capability",
                schema: "Identity",
                columns: table => new
                {
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Module = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Capability", x => x.Name);
                });

            migrationBuilder.CreateTable(
                name: "Contract",
                schema: "Contracts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ContractNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ContractName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContractType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ContractValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    LicensedSeats = table.Column<int>(type: "int", nullable: true),
                    LicenseKeyEncrypted = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    AutoRenew = table.Column<bool>(type: "bit", nullable: false),
                    RenewalCount = table.Column<int>(type: "int", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contract", x => x.Id);
                    table.CheckConstraint("CK_Contract_Window", "[EndDate] >= [StartDate]");
                });

            migrationBuilder.CreateTable(
                name: "CustomerSite",
                schema: "Allocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SiteName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Latitude = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    Longitude = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerSite", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Department",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DepartmentName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Department", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EmailSetting",
                schema: "Notifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProfileName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Host = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Port = table.Column<int>(type: "int", nullable: false),
                    UseSsl = table.Column<bool>(type: "bit", nullable: false),
                    FromAddress = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Username = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SmtpPasswordEncrypted = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailSetting", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Location",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LocationCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    LocationName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsHeadOffice = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Location", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Notification",
                schema: "Notifications",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    DeepLink = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    IsRead = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReadOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notification", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PhysicalVerificationCycle",
                schema: "Verification",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CycleName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    ClosedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhysicalVerificationCycle", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RequestCategory",
                schema: "ServiceDesk",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CategoryName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestCategory", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RequestStatus",
                schema: "ServiceDesk",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StatusName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsClosedState = table.Column<bool>(type: "bit", nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestStatus", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Role",
                schema: "Identity",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoleName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IsSystemRole = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Role", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "User",
                schema: "Identity",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Username = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    EmployeeId = table.Column<int>(type: "int", nullable: true),
                    MustChangePassword = table.Column<bool>(type: "bit", nullable: false),
                    IsLocked = table.Column<bool>(type: "bit", nullable: false),
                    FailedLoginAttempts = table.Column<int>(type: "int", nullable: false),
                    LastLoginOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HasAllBranches = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    MfaEnabled = table.Column<bool>(type: "bit", nullable: false),
                    MfaSecretEncrypted = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    MfaEnrolledOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MfaEnrollmentRequired = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_User", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Vendor",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VendorName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ContactPerson = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vendor", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AssetAcknowledgement",
                schema: "Allocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AllocationId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    DocumentPath = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    SignatureImagePath = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    SignedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ManagerUserId = table.Column<int>(type: "int", nullable: true),
                    ManagerApprovedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetAcknowledgement", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssetAcknowledgement_AssetAllocation_AllocationId",
                        column: x => x.AllocationId,
                        principalSchema: "Allocations",
                        principalTable: "AssetAllocation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssetReturnImage",
                schema: "Allocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AllocationId = table.Column<int>(type: "int", nullable: false),
                    ImagePath = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Caption = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CapturedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetReturnImage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssetReturnImage_AssetAllocation_AllocationId",
                        column: x => x.AllocationId,
                        principalSchema: "Allocations",
                        principalTable: "AssetAllocation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Asset",
                schema: "Assets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AssetName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SerialNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Hostname = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AssetCategoryId = table.Column<int>(type: "int", nullable: false),
                    AssetStatusId = table.Column<int>(type: "int", nullable: false),
                    CurrentLocationId = table.Column<int>(type: "int", nullable: true),
                    CurrentEmployeeId = table.Column<int>(type: "int", nullable: true),
                    DepartmentId = table.Column<int>(type: "int", nullable: true),
                    CostCenter = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    AcquisitionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    QrCodeValue = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    BarcodeValue = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ErpAssetNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    SapAssetNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    SapAssetClass = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    SapPlant = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LastSapSyncOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CalibrationStartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CalibrationEndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LastPhysicalCheckOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asset", x => x.Id);
                    table.CheckConstraint("CK_Asset_CalibrationWindow", "[CalibrationEndDate] IS NULL OR [CalibrationStartDate] IS NULL OR [CalibrationEndDate] >= [CalibrationStartDate]");
                    table.ForeignKey(
                        name: "FK_Asset_AssetCategory_AssetCategoryId",
                        column: x => x.AssetCategoryId,
                        principalSchema: "Assets",
                        principalTable: "AssetCategory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Asset_AssetStatus_AssetStatusId",
                        column: x => x.AssetStatusId,
                        principalSchema: "Assets",
                        principalTable: "AssetStatus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractAsset",
                schema: "Contracts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ContractId = table.Column<int>(type: "int", nullable: false),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    LinkedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractAsset", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractAsset_Contract_ContractId",
                        column: x => x.ContractId,
                        principalSchema: "Contracts",
                        principalTable: "Contract",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ContractDocument",
                schema: "Contracts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ContractId = table.Column<int>(type: "int", nullable: false),
                    FilePath = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: true),
                    UploadedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractDocument", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractDocument_Contract_ContractId",
                        column: x => x.ContractId,
                        principalSchema: "Contracts",
                        principalTable: "Contract",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ContractReminderLog",
                schema: "Contracts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ContractId = table.Column<int>(type: "int", nullable: false),
                    DaysBeforeExpiry = table.Column<int>(type: "int", nullable: false),
                    SentOnDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SentTo = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractReminderLog", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractReminderLog_Contract_ContractId",
                        column: x => x.ContractId,
                        principalSchema: "Contracts",
                        principalTable: "Contract",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssetSiteMapping",
                schema: "Allocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    CustomerSiteId = table.Column<int>(type: "int", nullable: false),
                    MappedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RemovedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetSiteMapping", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssetSiteMapping_CustomerSite_CustomerSiteId",
                        column: x => x.CustomerSiteId,
                        principalSchema: "Allocations",
                        principalTable: "CustomerSite",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Employee",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    DepartmentId = table.Column<int>(type: "int", nullable: true),
                    LocationId = table.Column<int>(type: "int", nullable: true),
                    ReportingManagerId = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Employee_Department_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "Organization",
                        principalTable: "Department",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Employee_Employee_ReportingManagerId",
                        column: x => x.ReportingManagerId,
                        principalSchema: "Organization",
                        principalTable: "Employee",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Employee_Location_LocationId",
                        column: x => x.LocationId,
                        principalSchema: "Organization",
                        principalTable: "Location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PhysicalVerification",
                schema: "Verification",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PhysicalVerificationCycleId = table.Column<int>(type: "int", nullable: false),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    ScannedQrValue = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    HasQrMismatch = table.Column<bool>(type: "bit", nullable: false),
                    WorkingCondition = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SerialVerified = table.Column<bool>(type: "bit", nullable: false),
                    GpsLatitude = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    GpsLongitude = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    PhotoPath = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    LocationId = table.Column<int>(type: "int", nullable: true),
                    HolderEmployeeId = table.Column<int>(type: "int", nullable: true),
                    StatusUpdatedToId = table.Column<int>(type: "int", nullable: true),
                    VerifiedByUserId = table.Column<int>(type: "int", nullable: false),
                    VerifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhysicalVerification", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PhysicalVerification_PhysicalVerificationCycle_PhysicalVerificationCycleId",
                        column: x => x.PhysicalVerificationCycleId,
                        principalSchema: "Verification",
                        principalTable: "PhysicalVerificationCycle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequestSubCategory",
                schema: "ServiceDesk",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequestCategoryId = table.Column<int>(type: "int", nullable: false),
                    SubCategoryName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestSubCategory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestSubCategory_RequestCategory_RequestCategoryId",
                        column: x => x.RequestCategoryId,
                        principalSchema: "ServiceDesk",
                        principalTable: "RequestCategory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ServiceRequest",
                schema: "ServiceDesk",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequestNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequestKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Priority = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestStatusId = table.Column<int>(type: "int", nullable: false),
                    RequestCategoryId = table.Column<int>(type: "int", nullable: true),
                    RequestSubCategoryId = table.Column<int>(type: "int", nullable: true),
                    AssetId = table.Column<int>(type: "int", nullable: true),
                    ManualAssetText = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RequestedByEmployeeId = table.Column<int>(type: "int", nullable: false),
                    OnBehalfOfEmployeeId = table.Column<int>(type: "int", nullable: true),
                    LocationId = table.Column<int>(type: "int", nullable: true),
                    AssignedToUserId = table.Column<int>(type: "int", nullable: true),
                    AssignedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Resolution = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceRequest", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServiceRequest_RequestStatus_RequestStatusId",
                        column: x => x.RequestStatusId,
                        principalSchema: "ServiceDesk",
                        principalTable: "RequestStatus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RoleCapability",
                schema: "Identity",
                columns: table => new
                {
                    RoleId = table.Column<int>(type: "int", nullable: false),
                    CapabilityName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleCapability", x => new { x.RoleId, x.CapabilityName });
                    table.ForeignKey(
                        name: "FK_RoleCapability_Role_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "Identity",
                        principalTable: "Role",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserBranch",
                schema: "Identity",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    LocationId = table.Column<int>(type: "int", nullable: false),
                    IsPrimary = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserBranch", x => new { x.UserId, x.LocationId });
                    table.ForeignKey(
                        name: "FK_UserBranch_User_UserId",
                        column: x => x.UserId,
                        principalSchema: "Identity",
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserCapabilityOverride",
                schema: "Identity",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    CapabilityName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    IsGranted = table.Column<bool>(type: "bit", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserCapabilityOverride", x => new { x.UserId, x.CapabilityName });
                    table.ForeignKey(
                        name: "FK_UserCapabilityOverride_User_UserId",
                        column: x => x.UserId,
                        principalSchema: "Identity",
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserRecoveryCode",
                schema: "Identity",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    CodeHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRecoveryCode", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserRecoveryCode_User_UserId",
                        column: x => x.UserId,
                        principalSchema: "Identity",
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserRole",
                schema: "Identity",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    RoleId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRole", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_UserRole_Role_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "Identity",
                        principalTable: "Role",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserRole_User_UserId",
                        column: x => x.UserId,
                        principalSchema: "Identity",
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssetEvent",
                schema: "Assets",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    EventOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PerformedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: true),
                    EmployeeNameSnapshot = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    LocationId = table.Column<int>(type: "int", nullable: true),
                    LocationNameSnapshot = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AllocationId = table.Column<int>(type: "int", nullable: true),
                    MovementId = table.Column<int>(type: "int", nullable: true),
                    ServiceRequestId = table.Column<int>(type: "int", nullable: true),
                    ContractId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetEvent", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssetEvent_Asset_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "Assets",
                        principalTable: "Asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssetHardwareDetail",
                schema: "Assets",
                columns: table => new
                {
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    Make = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ChassisType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Processor = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    MemoryGb = table.Column<int>(type: "int", nullable: true),
                    StorageGb = table.Column<int>(type: "int", nullable: true),
                    MonitorModel = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    MonitorSerialNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    MacAddress = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    IpAddress = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetHardwareDetail", x => x.AssetId);
                    table.ForeignKey(
                        name: "FK_AssetHardwareDetail_Asset_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "Assets",
                        principalTable: "Asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssetPurchaseDetail",
                schema: "Assets",
                columns: table => new
                {
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: true),
                    PurchaseOrderNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PurchaseDate = table.Column<DateOnly>(type: "date", nullable: true),
                    PurchaseCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    WarrantyStartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    WarrantyEndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetPurchaseDetail", x => x.AssetId);
                    table.CheckConstraint("CK_AssetPurchaseDetail_WarrantyWindow", "[WarrantyEndDate] IS NULL OR [WarrantyStartDate] IS NULL OR [WarrantyEndDate] >= [WarrantyStartDate]");
                    table.ForeignKey(
                        name: "FK_AssetPurchaseDetail_Asset_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "Assets",
                        principalTable: "Asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssetSoftwareDetail",
                schema: "Assets",
                columns: table => new
                {
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    OperatingSystem = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    OperatingSystemBuild = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    Architecture = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    OfficeVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    Antivirus = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    OsKeyEncrypted = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetSoftwareDetail", x => x.AssetId);
                    table.ForeignKey(
                        name: "FK_AssetSoftwareDetail_Asset_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "Assets",
                        principalTable: "Asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeApplication",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    ApplicationId = table.Column<int>(type: "int", nullable: false),
                    ApplicationLoginId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    GrantedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModifiedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeApplication", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeApplication_Application_ApplicationId",
                        column: x => x.ApplicationId,
                        principalSchema: "Organization",
                        principalTable: "Application",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeApplication_Employee_EmployeeId",
                        column: x => x.EmployeeId,
                        principalSchema: "Organization",
                        principalTable: "Employee",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NewServiceRequestDetail",
                schema: "ServiceDesk",
                columns: table => new
                {
                    ServiceRequestId = table.Column<int>(type: "int", nullable: false),
                    NeedsEmail = table.Column<bool>(type: "bit", nullable: false),
                    NeedsErp = table.Column<bool>(type: "bit", nullable: false),
                    NeedsDms = table.Column<bool>(type: "bit", nullable: false),
                    NeedsVpn = table.Column<bool>(type: "bit", nullable: false),
                    RequiredByDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NewServiceRequestDetail", x => x.ServiceRequestId);
                    table.ForeignKey(
                        name: "FK_NewServiceRequestDetail_ServiceRequest_ServiceRequestId",
                        column: x => x.ServiceRequestId,
                        principalSchema: "ServiceDesk",
                        principalTable: "ServiceRequest",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NewServiceRequestItem",
                schema: "ServiceDesk",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceRequestId = table.Column<int>(type: "int", nullable: false),
                    AssetCategoryId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Specification = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NewServiceRequestItem", x => x.Id);
                    table.CheckConstraint("CK_NewServiceRequestItem_PositiveQuantity", "[Quantity] > 0");
                    table.ForeignKey(
                        name: "FK_NewServiceRequestItem_ServiceRequest_ServiceRequestId",
                        column: x => x.ServiceRequestId,
                        principalSchema: "ServiceDesk",
                        principalTable: "ServiceRequest",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RequestAttachment",
                schema: "ServiceDesk",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceRequestId = table.Column<int>(type: "int", nullable: false),
                    AttachmentType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    FilePath = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: true),
                    UploadedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestAttachment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestAttachment_ServiceRequest_ServiceRequestId",
                        column: x => x.ServiceRequestId,
                        principalSchema: "ServiceDesk",
                        principalTable: "ServiceRequest",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RequestHistory",
                schema: "ServiceDesk",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceRequestId = table.Column<int>(type: "int", nullable: false),
                    EntryText = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    FromStatusId = table.Column<int>(type: "int", nullable: true),
                    ToStatusId = table.Column<int>(type: "int", nullable: true),
                    AssignedToUserId = table.Column<int>(type: "int", nullable: true),
                    OccurredOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PerformedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestHistory_ServiceRequest_ServiceRequestId",
                        column: x => x.ServiceRequestId,
                        principalSchema: "ServiceDesk",
                        principalTable: "ServiceRequest",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_Application_Name",
                schema: "Organization",
                table: "Application",
                column: "ApplicationName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Asset_AssetCategoryId",
                schema: "Assets",
                table: "Asset",
                column: "AssetCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Asset_AssetStatusId",
                schema: "Assets",
                table: "Asset",
                column: "AssetStatusId");

            migrationBuilder.CreateIndex(
                name: "IX_Asset_LocationStatus",
                schema: "Assets",
                table: "Asset",
                columns: new[] { "CurrentLocationId", "AssetStatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_Asset_Serial",
                schema: "Assets",
                table: "Asset",
                column: "SerialNumber");

            migrationBuilder.CreateIndex(
                name: "UX_Asset_Number",
                schema: "Assets",
                table: "Asset",
                column: "AssetNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Asset_QrCode",
                schema: "Assets",
                table: "Asset",
                column: "QrCodeValue",
                unique: true,
                filter: "[QrCodeValue] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Asset_SapNumber",
                schema: "Assets",
                table: "Asset",
                column: "SapAssetNumber",
                unique: true,
                filter: "[SapAssetNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_AssetAcknowledgement_Allocation",
                schema: "Allocations",
                table: "AssetAcknowledgement",
                column: "AllocationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssetAllocation_LocationEmployee",
                schema: "Allocations",
                table: "AssetAllocation",
                columns: new[] { "LocationId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "UX_AssetAllocation_OneActivePerAsset",
                schema: "Allocations",
                table: "AssetAllocation",
                column: "AssetId",
                unique: true,
                filter: "[ReturnedOnUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AssetAllocationApproval_Queue",
                schema: "Allocations",
                table: "AssetAllocationApproval",
                columns: new[] { "Status", "LocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_AssetCategory_ParentCategoryId",
                schema: "Assets",
                table: "AssetCategory",
                column: "ParentCategoryId");

            migrationBuilder.CreateIndex(
                name: "UX_AssetCategory_Name",
                schema: "Assets",
                table: "AssetCategory",
                column: "CategoryName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvent_Asset",
                schema: "Assets",
                table: "AssetEvent",
                columns: new[] { "AssetId", "EventOnUtc" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_AFA_Asset",
                schema: "Audit",
                table: "AssetFieldAudit",
                columns: new[] { "AssetId", "ChangedOnUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AssetMovement_Incoming",
                schema: "Movements",
                table: "AssetMovement",
                columns: new[] { "Status", "ToLocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_AssetReturnImage_AllocationId",
                schema: "Allocations",
                table: "AssetReturnImage",
                column: "AllocationId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetSiteMapping_CustomerSiteId",
                schema: "Allocations",
                table: "AssetSiteMapping",
                column: "CustomerSiteId");

            migrationBuilder.CreateIndex(
                name: "UX_AssetSiteMapping_OneActivePerAsset",
                schema: "Allocations",
                table: "AssetSiteMapping",
                column: "AssetId",
                unique: true,
                filter: "[RemovedOnUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_AssetStatus_Name",
                schema: "Assets",
                table: "AssetStatus",
                column: "StatusName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssetTransferRequest_Queue",
                schema: "Transfers",
                table: "AssetTransferRequest",
                columns: new[] { "Status", "FromLocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_AssetTransferRequest_SapPending",
                schema: "Transfers",
                table: "AssetTransferRequest",
                column: "SapSyncStatus",
                filter: "[SapSyncStatus] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_Contract_EndDate",
                schema: "Contracts",
                table: "Contract",
                column: "EndDate");

            migrationBuilder.CreateIndex(
                name: "UX_Contract_Number",
                schema: "Contracts",
                table: "Contract",
                column: "ContractNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ContractAsset_NoDuplicates",
                schema: "Contracts",
                table: "ContractAsset",
                columns: new[] { "ContractId", "AssetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractDocument_ContractId",
                schema: "Contracts",
                table: "ContractDocument",
                column: "ContractId");

            migrationBuilder.CreateIndex(
                name: "UX_ContractReminderLog_OncePerThreshold",
                schema: "Contracts",
                table: "ContractReminderLog",
                columns: new[] { "ContractId", "DaysBeforeExpiry" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Department_Name",
                schema: "Organization",
                table: "Department",
                column: "DepartmentName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_EmailSetting_Name",
                schema: "Notifications",
                table: "EmailSetting",
                column: "ProfileName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_EmailSetting_OneDefault",
                schema: "Notifications",
                table: "EmailSetting",
                column: "IsDefault",
                unique: true,
                filter: "[IsDefault] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_DepartmentId",
                schema: "Organization",
                table: "Employee",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Location",
                schema: "Organization",
                table: "Employee",
                columns: new[] { "LocationId", "FullName" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_ReportingManagerId",
                schema: "Organization",
                table: "Employee",
                column: "ReportingManagerId");

            migrationBuilder.CreateIndex(
                name: "UX_Employee_Code",
                schema: "Organization",
                table: "Employee",
                column: "EmployeeCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeApplication_ApplicationId",
                schema: "Organization",
                table: "EmployeeApplication",
                column: "ApplicationId");

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeApplication_OneActive",
                schema: "Organization",
                table: "EmployeeApplication",
                columns: new[] { "EmployeeId", "ApplicationId" },
                unique: true,
                filter: "[RevokedOnUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Location_Code",
                schema: "Organization",
                table: "Location",
                column: "LocationCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Location_OneHeadOffice",
                schema: "Organization",
                table: "Location",
                column: "IsHeadOffice",
                unique: true,
                filter: "[IsHeadOffice] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_NewServiceRequestItem_ServiceRequestId",
                schema: "ServiceDesk",
                table: "NewServiceRequestItem",
                column: "ServiceRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_Notification_UserUnread",
                schema: "Notifications",
                table: "Notification",
                columns: new[] { "UserId", "CreatedOnUtc" },
                descending: new[] { false, true },
                filter: "[IsRead] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_PhysicalVerification_Exceptions",
                schema: "Verification",
                table: "PhysicalVerification",
                columns: new[] { "LocationId", "WorkingCondition" });

            migrationBuilder.CreateIndex(
                name: "UX_PhysicalVerification_OnePerAssetPerCycle",
                schema: "Verification",
                table: "PhysicalVerification",
                columns: new[] { "PhysicalVerificationCycleId", "AssetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_PhysicalVerificationCycle_Name",
                schema: "Verification",
                table: "PhysicalVerificationCycle",
                column: "CycleName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequestAttachment_ServiceRequestId",
                schema: "ServiceDesk",
                table: "RequestAttachment",
                column: "ServiceRequestId");

            migrationBuilder.CreateIndex(
                name: "UX_RequestCategory_Name",
                schema: "ServiceDesk",
                table: "RequestCategory",
                column: "CategoryName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequestHistory_Request",
                schema: "ServiceDesk",
                table: "RequestHistory",
                columns: new[] { "ServiceRequestId", "OccurredOnUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_RequestStatus_Name",
                schema: "ServiceDesk",
                table: "RequestStatus",
                column: "StatusName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_RequestSubCategory_Name",
                schema: "ServiceDesk",
                table: "RequestSubCategory",
                columns: new[] { "RequestCategoryId", "SubCategoryName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Role_Name",
                schema: "Identity",
                table: "Role",
                column: "RoleName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequest_Queue",
                schema: "ServiceDesk",
                table: "ServiceRequest",
                columns: new[] { "RequestStatusId", "LocationId", "Priority" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequest_Requester",
                schema: "ServiceDesk",
                table: "ServiceRequest",
                column: "RequestedByEmployeeId");

            migrationBuilder.CreateIndex(
                name: "UX_ServiceRequest_Number",
                schema: "ServiceDesk",
                table: "ServiceRequest",
                column: "RequestNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_User_Employee",
                schema: "Identity",
                table: "User",
                column: "EmployeeId",
                unique: true,
                filter: "[EmployeeId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_User_Username",
                schema: "Identity",
                table: "User",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_UserBranch_OnePrimary",
                schema: "Identity",
                table: "UserBranch",
                column: "UserId",
                unique: true,
                filter: "[IsPrimary] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_UserRecoveryCode_UserUnused",
                schema: "Identity",
                table: "UserRecoveryCode",
                columns: new[] { "UserId", "UsedOnUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_UserRole_RoleId",
                schema: "Identity",
                table: "UserRole",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "UX_Vendor_Name",
                schema: "Organization",
                table: "Vendor",
                column: "VendorName",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AssetAcknowledgement",
                schema: "Allocations");

            migrationBuilder.DropTable(
                name: "AssetAllocationApproval",
                schema: "Allocations");

            migrationBuilder.DropTable(
                name: "AssetEvent",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "AssetFieldAudit",
                schema: "Audit");

            migrationBuilder.DropTable(
                name: "AssetHardwareDetail",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "AssetMovement",
                schema: "Movements");

            migrationBuilder.DropTable(
                name: "AssetPurchaseDetail",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "AssetReturnImage",
                schema: "Allocations");

            migrationBuilder.DropTable(
                name: "AssetSiteMapping",
                schema: "Allocations");

            migrationBuilder.DropTable(
                name: "AssetSoftwareDetail",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "AssetTransferRequest",
                schema: "Transfers");

            migrationBuilder.DropTable(
                name: "Capability",
                schema: "Identity");

            migrationBuilder.DropTable(
                name: "ContractAsset",
                schema: "Contracts");

            migrationBuilder.DropTable(
                name: "ContractDocument",
                schema: "Contracts");

            migrationBuilder.DropTable(
                name: "ContractReminderLog",
                schema: "Contracts");

            migrationBuilder.DropTable(
                name: "EmailSetting",
                schema: "Notifications");

            migrationBuilder.DropTable(
                name: "EmployeeApplication",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "NewServiceRequestDetail",
                schema: "ServiceDesk");

            migrationBuilder.DropTable(
                name: "NewServiceRequestItem",
                schema: "ServiceDesk");

            migrationBuilder.DropTable(
                name: "Notification",
                schema: "Notifications");

            migrationBuilder.DropTable(
                name: "PhysicalVerification",
                schema: "Verification");

            migrationBuilder.DropTable(
                name: "RequestAttachment",
                schema: "ServiceDesk");

            migrationBuilder.DropTable(
                name: "RequestHistory",
                schema: "ServiceDesk");

            migrationBuilder.DropTable(
                name: "RequestSubCategory",
                schema: "ServiceDesk");

            migrationBuilder.DropTable(
                name: "RoleCapability",
                schema: "Identity");

            migrationBuilder.DropTable(
                name: "UserBranch",
                schema: "Identity");

            migrationBuilder.DropTable(
                name: "UserCapabilityOverride",
                schema: "Identity");

            migrationBuilder.DropTable(
                name: "UserRecoveryCode",
                schema: "Identity");

            migrationBuilder.DropTable(
                name: "UserRole",
                schema: "Identity");

            migrationBuilder.DropTable(
                name: "Vendor",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "AssetAllocation",
                schema: "Allocations");

            migrationBuilder.DropTable(
                name: "CustomerSite",
                schema: "Allocations");

            migrationBuilder.DropTable(
                name: "Asset",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "Contract",
                schema: "Contracts");

            migrationBuilder.DropTable(
                name: "Application",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "Employee",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "PhysicalVerificationCycle",
                schema: "Verification");

            migrationBuilder.DropTable(
                name: "ServiceRequest",
                schema: "ServiceDesk");

            migrationBuilder.DropTable(
                name: "RequestCategory",
                schema: "ServiceDesk");

            migrationBuilder.DropTable(
                name: "Role",
                schema: "Identity");

            migrationBuilder.DropTable(
                name: "User",
                schema: "Identity");

            migrationBuilder.DropTable(
                name: "AssetCategory",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "AssetStatus",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "Department",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "Location",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "RequestStatus",
                schema: "ServiceDesk");

            migrationBuilder.DropSequence(
                name: "RequestNumberSequence",
                schema: "ServiceDesk");
        }
    }
}
