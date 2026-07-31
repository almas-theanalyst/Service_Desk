using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Api.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSapSyncWatermark : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SapSyncWatermark",
                schema: "SapSync",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SyncType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LastChangedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SapSyncWatermark", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "UX_SapSyncWatermark_Type",
                schema: "SapSync",
                table: "SapSyncWatermark",
                column: "SyncType",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SapSyncWatermark",
                schema: "SapSync");
        }
    }
}
