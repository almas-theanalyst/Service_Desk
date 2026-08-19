using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Modules.Transfers.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameLocationToBranch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetTransferRequest_TypePair",
                schema: "Transfers",
                table: "AssetTransferRequest");

            migrationBuilder.RenameColumn(
                name: "ToLocationId",
                schema: "Transfers",
                table: "AssetTransferRequest",
                newName: "ToBranchId");

            migrationBuilder.RenameColumn(
                name: "FromLocationId",
                schema: "Transfers",
                table: "AssetTransferRequest",
                newName: "FromBranchId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetTransferRequest_TypePair",
                schema: "Transfers",
                table: "AssetTransferRequest",
                sql: "(([TransferType] = 'Employee' AND [ToEmployeeId] IS NOT NULL) OR ([TransferType] = 'Department' AND [ToDepartmentId] IS NOT NULL) OR ([TransferType] = 'Branch' AND [ToBranchId] IS NOT NULL) OR ([TransferType] = 'CostCenter' AND [ToCostCenter] IS NOT NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetTransferRequest_TypePair",
                schema: "Transfers",
                table: "AssetTransferRequest");

            migrationBuilder.RenameColumn(
                name: "ToBranchId",
                schema: "Transfers",
                table: "AssetTransferRequest",
                newName: "ToLocationId");

            migrationBuilder.RenameColumn(
                name: "FromBranchId",
                schema: "Transfers",
                table: "AssetTransferRequest",
                newName: "FromLocationId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetTransferRequest_TypePair",
                schema: "Transfers",
                table: "AssetTransferRequest",
                sql: "(([TransferType] = 'Employee' AND [ToEmployeeId] IS NOT NULL) OR ([TransferType] = 'Department' AND [ToDepartmentId] IS NOT NULL) OR ([TransferType] = 'Branch' AND [ToLocationId] IS NOT NULL) OR ([TransferType] = 'CostCenter' AND [ToCostCenter] IS NOT NULL))");
        }
    }
}
