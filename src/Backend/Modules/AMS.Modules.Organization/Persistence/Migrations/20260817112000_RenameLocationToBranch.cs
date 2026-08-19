using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Modules.Organization.Persistence.Migrations;

/// <inheritdoc />
public partial class RenameLocationToBranch : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_Employee_Location_LocationId", schema: "Organization", table: "Employee");
        migrationBuilder.DropForeignKey(name: "FK_Location_Region_RegionId", schema: "Organization", table: "Location");

        migrationBuilder.RenameTable(name: "Location", schema: "Organization", newName: "Branch", newSchema: "Organization");
        migrationBuilder.RenameColumn(name: "LocationCode", schema: "Organization", table: "Branch", newName: "BranchCode");
        migrationBuilder.RenameColumn(name: "LocationName", schema: "Organization", table: "Branch", newName: "BranchName");
        migrationBuilder.RenameColumn(name: "LocationId", schema: "Organization", table: "Employee", newName: "BranchId");
        migrationBuilder.RenameIndex(name: "IX_Employee_Location", schema: "Organization", table: "Employee", newName: "IX_Employee_Branch");
        migrationBuilder.RenameIndex(name: "IX_Location_RegionId", schema: "Organization", table: "Branch", newName: "IX_Branch_RegionId");
        migrationBuilder.RenameIndex(name: "UX_Location_Code", schema: "Organization", table: "Branch", newName: "UX_Branch_Code");
        migrationBuilder.RenameIndex(name: "UX_Location_OneHeadOffice", schema: "Organization", table: "Branch", newName: "UX_Branch_OneHeadOffice");

        migrationBuilder.Sql("EXEC sp_rename N'[Organization].[PK_Location]', N'PK_Branch', N'OBJECT';");
        migrationBuilder.Sql("EXEC sp_rename N'[Organization].[DF_Location_TimeZoneId]', N'DF_Branch_TimeZoneId', N'OBJECT';");

        migrationBuilder.AddForeignKey(name: "FK_Branch_Region_RegionId", schema: "Organization", table: "Branch", column: "RegionId", principalSchema: "Organization", principalTable: "Region", principalColumn: "Id");
        migrationBuilder.AddForeignKey(name: "FK_Employee_Branch_BranchId", schema: "Organization", table: "Employee", column: "BranchId", principalSchema: "Organization", principalTable: "Branch", principalColumn: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_Employee_Branch_BranchId", schema: "Organization", table: "Employee");
        migrationBuilder.DropForeignKey(name: "FK_Branch_Region_RegionId", schema: "Organization", table: "Branch");

        migrationBuilder.Sql("EXEC sp_rename N'[Organization].[DF_Branch_TimeZoneId]', N'DF_Location_TimeZoneId', N'OBJECT';");
        migrationBuilder.Sql("EXEC sp_rename N'[Organization].[PK_Branch]', N'PK_Location', N'OBJECT';");

        migrationBuilder.RenameIndex(name: "UX_Branch_OneHeadOffice", schema: "Organization", table: "Branch", newName: "UX_Location_OneHeadOffice");
        migrationBuilder.RenameIndex(name: "UX_Branch_Code", schema: "Organization", table: "Branch", newName: "UX_Location_Code");
        migrationBuilder.RenameIndex(name: "IX_Branch_RegionId", schema: "Organization", table: "Branch", newName: "IX_Location_RegionId");
        migrationBuilder.RenameIndex(name: "IX_Employee_Branch", schema: "Organization", table: "Employee", newName: "IX_Employee_Location");
        migrationBuilder.RenameColumn(name: "BranchId", schema: "Organization", table: "Employee", newName: "LocationId");
        migrationBuilder.RenameColumn(name: "BranchName", schema: "Organization", table: "Branch", newName: "LocationName");
        migrationBuilder.RenameColumn(name: "BranchCode", schema: "Organization", table: "Branch", newName: "LocationCode");
        migrationBuilder.RenameTable(name: "Branch", schema: "Organization", newName: "Location", newSchema: "Organization");

        migrationBuilder.AddForeignKey(name: "FK_Location_Region_RegionId", schema: "Organization", table: "Location", column: "RegionId", principalSchema: "Organization", principalTable: "Region", principalColumn: "Id");
        migrationBuilder.AddForeignKey(name: "FK_Employee_Location_LocationId", schema: "Organization", table: "Employee", column: "LocationId", principalSchema: "Organization", principalTable: "Location", principalColumn: "Id");
    }
}
