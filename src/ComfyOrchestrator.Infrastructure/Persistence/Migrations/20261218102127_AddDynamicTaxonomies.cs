using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDynamicTaxonomies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TaxonomyItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Domain = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    GroupKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Code = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    LegacyName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    LegacyIntId = table.Column<int>(type: "INTEGER", nullable: true),
                    DisplayNameEn = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    DisplayNameFa = table.Column<string>(type: "TEXT", maxLength: 160, nullable: true),
                    ShortLabel = table.Column<string>(type: "TEXT", maxLength: 48, nullable: true),
                    BadgeColor = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsSystem = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    MetadataJson = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "{}"),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxonomyItems", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyItems_Domain_GroupKey_SortOrder",
                table: "TaxonomyItems",
                columns: new[] { "Domain", "GroupKey", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyItems_GroupKey_Code",
                table: "TaxonomyItems",
                columns: new[] { "GroupKey", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TaxonomyItems");
        }
    }
}
