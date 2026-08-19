using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Modules.Movements.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameLocationToBranch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MovementBatch_DifferentBranches",
                schema: "Movements",
                table: "MovementBatch");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetMovement_DifferentBranches",
                schema: "Movements",
                table: "AssetMovement");

            migrationBuilder.RenameColumn(
                name: "ToLocationId",
                schema: "Movements",
                table: "MovementBatch",
                newName: "ToBranchId");

            migrationBuilder.RenameColumn(
                name: "FromLocationId",
                schema: "Movements",
                table: "MovementBatch",
                newName: "FromBranchId");

            migrationBuilder.RenameColumn(
                name: "ToLocationId",
                schema: "Movements",
                table: "AssetMovement",
                newName: "ToBranchId");

            migrationBuilder.RenameColumn(
                name: "FromLocationId",
                schema: "Movements",
                table: "AssetMovement",
                newName: "FromBranchId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MovementBatch_DifferentBranches",
                schema: "Movements",
                table: "MovementBatch",
                sql: "([FromBranchId] <> [ToBranchId])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetMovement_DifferentBranches",
                schema: "Movements",
                table: "AssetMovement",
                sql: "([FromBranchId] <> [ToBranchId])");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MovementBatch_DifferentBranches",
                schema: "Movements",
                table: "MovementBatch");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetMovement_DifferentBranches",
                schema: "Movements",
                table: "AssetMovement");

            migrationBuilder.RenameColumn(
                name: "ToBranchId",
                schema: "Movements",
                table: "MovementBatch",
                newName: "ToLocationId");

            migrationBuilder.RenameColumn(
                name: "FromBranchId",
                schema: "Movements",
                table: "MovementBatch",
                newName: "FromLocationId");

            migrationBuilder.RenameColumn(
                name: "ToBranchId",
                schema: "Movements",
                table: "AssetMovement",
                newName: "ToLocationId");

            migrationBuilder.RenameColumn(
                name: "FromBranchId",
                schema: "Movements",
                table: "AssetMovement",
                newName: "FromLocationId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MovementBatch_DifferentBranches",
                schema: "Movements",
                table: "MovementBatch",
                sql: "([FromLocationId] <> [ToLocationId])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetMovement_DifferentBranches",
                schema: "Movements",
                table: "AssetMovement",
                sql: "([FromLocationId] <> [ToLocationId])");
        }
    }
}
