using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Modules.Allocations.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameLocationToBranch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "BranchLocationId",
                schema: "Allocations",
                table: "AssetHandover",
                newName: "BranchId");

            migrationBuilder.RenameColumn(
                name: "LocationId",
                schema: "Allocations",
                table: "AssetAllocationApproval",
                newName: "BranchId");

            migrationBuilder.RenameColumn(
                name: "LocationId",
                schema: "Allocations",
                table: "AssetAllocation",
                newName: "BranchId");

            migrationBuilder.RenameIndex(
                name: "IX_AssetAllocation_LocationEmployee",
                schema: "Allocations",
                table: "AssetAllocation",
                newName: "IX_AssetAllocation_BranchEmployee");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "BranchId",
                schema: "Allocations",
                table: "AssetHandover",
                newName: "BranchLocationId");

            migrationBuilder.RenameColumn(
                name: "BranchId",
                schema: "Allocations",
                table: "AssetAllocationApproval",
                newName: "LocationId");

            migrationBuilder.RenameColumn(
                name: "BranchId",
                schema: "Allocations",
                table: "AssetAllocation",
                newName: "LocationId");

            migrationBuilder.RenameIndex(
                name: "IX_AssetAllocation_BranchEmployee",
                schema: "Allocations",
                table: "AssetAllocation",
                newName: "IX_AssetAllocation_LocationEmployee");
        }
    }
}
