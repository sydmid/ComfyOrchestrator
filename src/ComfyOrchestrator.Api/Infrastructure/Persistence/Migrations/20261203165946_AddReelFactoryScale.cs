using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReelFactoryScale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "MaterialKits",
                type: "TEXT",
                nullable: false,
                defaultValue: "Other");

            migrationBuilder.AddColumn<string>(
                name: "ComparisonClaimFa",
                table: "MaterialKits",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DurabilityClaimFa",
                table: "MaterialKits",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HookClaimFa",
                table: "MaterialKits",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LuxuryClaimFa",
                table: "MaterialKits",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreferredRecipeId",
                table: "MaterialKits",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UseCaseClaimFa",
                table: "MaterialKits",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Category",
                table: "MaterialKits");

            migrationBuilder.DropColumn(
                name: "ComparisonClaimFa",
                table: "MaterialKits");

            migrationBuilder.DropColumn(
                name: "DurabilityClaimFa",
                table: "MaterialKits");

            migrationBuilder.DropColumn(
                name: "HookClaimFa",
                table: "MaterialKits");

            migrationBuilder.DropColumn(
                name: "LuxuryClaimFa",
                table: "MaterialKits");

            migrationBuilder.DropColumn(
                name: "PreferredRecipeId",
                table: "MaterialKits");

            migrationBuilder.DropColumn(
                name: "UseCaseClaimFa",
                table: "MaterialKits");
        }
    }
}
