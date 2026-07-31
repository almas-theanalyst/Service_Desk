using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Api.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOneActiveCycleIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "UX_PhysicalVerificationCycle_OneActive",
                schema: "Verification",
                table: "PhysicalVerificationCycle",
                column: "IsActive",
                unique: true,
                filter: "[IsActive] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_PhysicalVerificationCycle_OneActive",
                schema: "Verification",
                table: "PhysicalVerificationCycle");
        }
    }
}
