using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetDerivedFromAsset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DerivedFromAssetId",
                table: "Assets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Assets_DerivedFromAssetId",
                table: "Assets",
                column: "DerivedFromAssetId");

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_Assets_DerivedFromAssetId",
                table: "Assets",
                column: "DerivedFromAssetId",
                principalTable: "Assets",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assets_Assets_DerivedFromAssetId",
                table: "Assets");

            migrationBuilder.DropIndex(
                name: "IX_Assets_DerivedFromAssetId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "DerivedFromAssetId",
                table: "Assets");
        }
    }
}
