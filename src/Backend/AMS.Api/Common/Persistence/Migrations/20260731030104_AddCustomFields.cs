using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Api.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomFieldDefinition",
                schema: "Assets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetCategoryId = table.Column<int>(type: "int", nullable: false),
                    FieldName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    DisplayLabel = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FieldType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    MinValue = table.Column<decimal>(type: "decimal(18,4)", nullable: true),
                    MaxValue = table.Column<decimal>(type: "decimal(18,4)", nullable: true),
                    ValidationRegex = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    DefaultValue = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomFieldDefinition", x => x.Id);
                    table.CheckConstraint("CK_CustomFieldDefinition_Range", "[MinValue] IS NULL OR [MaxValue] IS NULL OR [MaxValue] >= [MinValue]");
                    table.ForeignKey(
                        name: "FK_CustomFieldDefinition_AssetCategory_AssetCategoryId",
                        column: x => x.AssetCategoryId,
                        principalSchema: "Assets",
                        principalTable: "AssetCategory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomFieldOption",
                schema: "Assets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomFieldDefinitionId = table.Column<int>(type: "int", nullable: false),
                    OptionValue = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomFieldOption", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomFieldOption_CustomFieldDefinition_CustomFieldDefinitionId",
                        column: x => x.CustomFieldDefinitionId,
                        principalSchema: "Assets",
                        principalTable: "CustomFieldDefinition",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssetCustomValue",
                schema: "Assets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    CustomFieldDefinitionId = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ValueNumber = table.Column<decimal>(type: "decimal(18,4)", nullable: true),
                    ValueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    OptionId = table.Column<int>(type: "int", nullable: true),
                    UpdatedOnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetCustomValue", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssetCustomValue_Asset_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "Assets",
                        principalTable: "Asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssetCustomValue_CustomFieldDefinition_CustomFieldDefinitionId",
                        column: x => x.CustomFieldDefinitionId,
                        principalSchema: "Assets",
                        principalTable: "CustomFieldDefinition",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssetCustomValue_CustomFieldOption_OptionId",
                        column: x => x.OptionId,
                        principalSchema: "Assets",
                        principalTable: "CustomFieldOption",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AssetCustomValue_NumericLookup",
                schema: "Assets",
                table: "AssetCustomValue",
                columns: new[] { "CustomFieldDefinitionId", "ValueNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_AssetCustomValue_OptionId",
                schema: "Assets",
                table: "AssetCustomValue",
                column: "OptionId");

            migrationBuilder.CreateIndex(
                name: "UX_AssetCustomValue_AssetField",
                schema: "Assets",
                table: "AssetCustomValue",
                columns: new[] { "AssetId", "CustomFieldDefinitionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_CustomFieldDefinition_CategoryField",
                schema: "Assets",
                table: "CustomFieldDefinition",
                columns: new[] { "AssetCategoryId", "FieldName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_CustomFieldOption_Value",
                schema: "Assets",
                table: "CustomFieldOption",
                columns: new[] { "CustomFieldDefinitionId", "OptionValue" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AssetCustomValue",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "CustomFieldOption",
                schema: "Assets");

            migrationBuilder.DropTable(
                name: "CustomFieldDefinition",
                schema: "Assets");
        }
    }
}
