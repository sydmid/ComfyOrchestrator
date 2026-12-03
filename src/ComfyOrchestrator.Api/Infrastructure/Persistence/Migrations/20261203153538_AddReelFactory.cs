using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReelFactory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MaterialKitId",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShotArchetype",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VisualCueSummary",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MaterialKitId",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShotArchetype",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VisualCueSummary",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsReusableMotionRef",
                table: "Assets",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "MaterialKitId",
                table: "Assets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuggestedArchetype",
                table: "Assets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MaterialKits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    NameEn = table.Column<string>(type: "TEXT", nullable: false),
                    NameFa = table.Column<string>(type: "TEXT", nullable: false),
                    Slug = table.Column<string>(type: "TEXT", nullable: false),
                    SellingPointsJson = table.Column<string>(type: "TEXT", nullable: false),
                    CtaTextFa = table.Column<string>(type: "TEXT", nullable: true),
                    DefaultAspectRatio = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialKits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReelDrafts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MaterialKitId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    TargetDurationSec = table.Column<double>(type: "REAL", nullable: false),
                    FarsiWordsPerSec = table.Column<double>(type: "REAL", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    OutputMp4Path = table.Column<string>(type: "TEXT", nullable: true),
                    CueSheetJsonPath = table.Column<string>(type: "TEXT", nullable: true),
                    ElevenLabsPromptPath = table.Column<string>(type: "TEXT", nullable: true),
                    ActualDurationSec = table.Column<double>(type: "REAL", nullable: true),
                    ErrorMessage = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReelDrafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReelDrafts_MaterialKits_MaterialKitId",
                        column: x => x.MaterialKitId,
                        principalTable: "MaterialKits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReelSlots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReelDraftId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrderIndex = table.Column<int>(type: "INTEGER", nullable: false),
                    OutputClipId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ShotArchetype = table.Column<string>(type: "TEXT", nullable: false),
                    TrimStartSec = table.Column<double>(type: "REAL", nullable: false),
                    TrimEndSec = table.Column<double>(type: "REAL", nullable: false),
                    VisualCueOverride = table.Column<string>(type: "TEXT", nullable: true),
                    SellingPointIndex = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReelSlots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReelSlots_OutputClips_OutputClipId",
                        column: x => x.OutputClipId,
                        principalTable: "OutputClips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReelSlots_ReelDrafts_ReelDraftId",
                        column: x => x.ReelDraftId,
                        principalTable: "ReelDrafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_MaterialKitId_ShotArchetype",
                table: "OutputClips",
                columns: new[] { "MaterialKitId", "ShotArchetype" });

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_MaterialKitId",
                table: "Jobs",
                column: "MaterialKitId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_MaterialKitId",
                table: "Assets",
                column: "MaterialKitId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialKits_Slug",
                table: "MaterialKits",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReelDrafts_MaterialKitId_CreatedAt",
                table: "ReelDrafts",
                columns: new[] { "MaterialKitId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReelSlots_OutputClipId",
                table: "ReelSlots",
                column: "OutputClipId");

            migrationBuilder.CreateIndex(
                name: "IX_ReelSlots_ReelDraftId_OrderIndex",
                table: "ReelSlots",
                columns: new[] { "ReelDraftId", "OrderIndex" });

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_MaterialKits_MaterialKitId",
                table: "Assets",
                column: "MaterialKitId",
                principalTable: "MaterialKits",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Jobs_MaterialKits_MaterialKitId",
                table: "Jobs",
                column: "MaterialKitId",
                principalTable: "MaterialKits",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_OutputClips_MaterialKits_MaterialKitId",
                table: "OutputClips",
                column: "MaterialKitId",
                principalTable: "MaterialKits",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assets_MaterialKits_MaterialKitId",
                table: "Assets");

            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_MaterialKits_MaterialKitId",
                table: "Jobs");

            migrationBuilder.DropForeignKey(
                name: "FK_OutputClips_MaterialKits_MaterialKitId",
                table: "OutputClips");

            migrationBuilder.DropTable(
                name: "ReelSlots");

            migrationBuilder.DropTable(
                name: "ReelDrafts");

            migrationBuilder.DropTable(
                name: "MaterialKits");

            migrationBuilder.DropIndex(
                name: "IX_OutputClips_MaterialKitId_ShotArchetype",
                table: "OutputClips");

            migrationBuilder.DropIndex(
                name: "IX_Jobs_MaterialKitId",
                table: "Jobs");

            migrationBuilder.DropIndex(
                name: "IX_Assets_MaterialKitId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "MaterialKitId",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "ShotArchetype",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "VisualCueSummary",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "MaterialKitId",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "ShotArchetype",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "VisualCueSummary",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "IsReusableMotionRef",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "MaterialKitId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "SuggestedArchetype",
                table: "Assets");
        }
    }
}
