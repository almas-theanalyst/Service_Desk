using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Modules.Assets.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameLocationToBranch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_AssetHolding_AssetLocation",
                schema: "Assets",
                table: "AssetHolding");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetHolding_OnePlaceKind",
                schema: "Assets",
                table: "AssetHolding");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_BulkNotHeld",
                schema: "Assets",
                table: "Asset");

            migrationBuilder.RenameColumn(
                name: "LocationId",
                schema: "Assets",
                table: "AssetHolding",
                newName: "BranchId");

            migrationBuilder.RenameIndex(
                name: "IX_AssetHolding_Location",
                schema: "Assets",
                table: "AssetHolding",
                newName: "IX_AssetHolding_Branch");

            migrationBuilder.RenameColumn(
                name: "LocationNameSnapshot",
                schema: "Assets",
                table: "AssetEvent",
                newName: "BranchNameSnapshot");

            migrationBuilder.RenameColumn(
                name: "LocationId",
                schema: "Assets",
                table: "AssetEvent",
                newName: "BranchId");

            migrationBuilder.RenameColumn(
                name: "CurrentLocationId",
                schema: "Assets",
                table: "Asset",
                newName: "CurrentBranchId");

            migrationBuilder.RenameIndex(
                name: "IX_Asset_LocationStatus",
                schema: "Assets",
                table: "Asset",
                newName: "IX_Asset_BranchStatus");

            migrationBuilder.CreateIndex(
                name: "UX_AssetHolding_AssetBranch",
                schema: "Assets",
                table: "AssetHolding",
                columns: new[] { "AssetId", "BranchId" },
                unique: true,
                filter: "[BranchId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetHolding_OnePlaceKind",
                schema: "Assets",
                table: "AssetHolding",
                sql: "(([BranchId] IS NOT NULL AND [CustomerSiteId] IS NULL) OR ([BranchId] IS NULL AND [CustomerSiteId] IS NOT NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_BulkNotHeld",
                schema: "Assets",
                table: "Asset",
                sql: "([IsBulk] = 0 OR ([CurrentEmployeeId] IS NULL AND [CurrentBranchId] IS NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_AssetHolding_AssetBranch",
                schema: "Assets",
                table: "AssetHolding");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetHolding_OnePlaceKind",
                schema: "Assets",
                table: "AssetHolding");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_BulkNotHeld",
                schema: "Assets",
                table: "Asset");

            migrationBuilder.RenameColumn(
                name: "BranchId",
                schema: "Assets",
                table: "AssetHolding",
                newName: "LocationId");

            migrationBuilder.RenameIndex(
                name: "IX_AssetHolding_Branch",
                schema: "Assets",
                table: "AssetHolding",
                newName: "IX_AssetHolding_Location");

            migrationBuilder.RenameColumn(
                name: "BranchNameSnapshot",
                schema: "Assets",
                table: "AssetEvent",
                newName: "LocationNameSnapshot");

            migrationBuilder.RenameColumn(
                name: "BranchId",
                schema: "Assets",
                table: "AssetEvent",
                newName: "LocationId");

            migrationBuilder.RenameColumn(
                name: "CurrentBranchId",
                schema: "Assets",
                table: "Asset",
                newName: "CurrentLocationId");

            migrationBuilder.RenameIndex(
                name: "IX_Asset_BranchStatus",
                schema: "Assets",
                table: "Asset",
                newName: "IX_Asset_LocationStatus");

            migrationBuilder.CreateIndex(
                name: "UX_AssetHolding_AssetLocation",
                schema: "Assets",
                table: "AssetHolding",
                columns: new[] { "AssetId", "LocationId" },
                unique: true,
                filter: "[LocationId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetHolding_OnePlaceKind",
                schema: "Assets",
                table: "AssetHolding",
                sql: "(([LocationId] IS NOT NULL AND [CustomerSiteId] IS NULL) OR ([LocationId] IS NULL AND [CustomerSiteId] IS NOT NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_BulkNotHeld",
                schema: "Assets",
                table: "Asset",
                sql: "([IsBulk] = 0 OR ([CurrentEmployeeId] IS NULL AND [CurrentLocationId] IS NULL))");
        }
    }
}
