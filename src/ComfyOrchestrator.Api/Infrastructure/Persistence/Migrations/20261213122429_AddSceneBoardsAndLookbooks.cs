using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSceneBoardsAndLookbooks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LookbookSubjectId",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SceneBoardId",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShotCode",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LookbookSubjectId",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SceneBoardId",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShotCode",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LookbookSubjectId",
                table: "Assets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SceneBoardId",
                table: "Assets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShotCode",
                table: "Assets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SceneBoards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    SceneNumber = table.Column<string>(type: "TEXT", nullable: false),
                    Slug = table.Column<string>(type: "TEXT", nullable: false),
                    Synopsis = table.Column<string>(type: "TEXT", nullable: true),
                    LocationNotes = table.Column<string>(type: "TEXT", nullable: true),
                    TimeOfDay = table.Column<string>(type: "TEXT", nullable: true),
                    MoodPaletteNotes = table.Column<string>(type: "TEXT", nullable: true),
                    DefaultOutputProfile = table.Column<string>(type: "TEXT", nullable: false),
                    TargetFps = table.Column<double>(type: "REAL", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SceneBoards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SceneBoards_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LookbookSubjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SceneBoardId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Slug = table.Column<string>(type: "TEXT", nullable: false),
                    PromptAnchorText = table.Column<string>(type: "TEXT", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: true),
                    PrimaryReferenceAssetId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LookbookSubjects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LookbookSubjects_Assets_PrimaryReferenceAssetId",
                        column: x => x.PrimaryReferenceAssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_LookbookSubjects_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LookbookSubjects_SceneBoards_SceneBoardId",
                        column: x => x.SceneBoardId,
                        principalTable: "SceneBoards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_LookbookSubjectId",
                table: "OutputClips",
                column: "LookbookSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_SceneBoardId",
                table: "OutputClips",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_LookbookSubjectId",
                table: "Jobs",
                column: "LookbookSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_SceneBoardId",
                table: "Jobs",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_LookbookSubjectId",
                table: "Assets",
                column: "LookbookSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_SceneBoardId",
                table: "Assets",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_LookbookSubjects_PrimaryReferenceAssetId",
                table: "LookbookSubjects",
                column: "PrimaryReferenceAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_LookbookSubjects_ProjectId_Slug",
                table: "LookbookSubjects",
                columns: new[] { "ProjectId", "Slug" });

            migrationBuilder.CreateIndex(
                name: "IX_LookbookSubjects_SceneBoardId",
                table: "LookbookSubjects",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_SceneBoards_ProjectId",
                table: "SceneBoards",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_SceneBoards_Slug",
                table: "SceneBoards",
                column: "Slug",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_LookbookSubjects_LookbookSubjectId",
                table: "Assets",
                column: "LookbookSubjectId",
                principalTable: "LookbookSubjects",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_SceneBoards_SceneBoardId",
                table: "Assets",
                column: "SceneBoardId",
                principalTable: "SceneBoards",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Jobs_LookbookSubjects_LookbookSubjectId",
                table: "Jobs",
                column: "LookbookSubjectId",
                principalTable: "LookbookSubjects",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Jobs_SceneBoards_SceneBoardId",
                table: "Jobs",
                column: "SceneBoardId",
                principalTable: "SceneBoards",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_OutputClips_LookbookSubjects_LookbookSubjectId",
                table: "OutputClips",
                column: "LookbookSubjectId",
                principalTable: "LookbookSubjects",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_OutputClips_SceneBoards_SceneBoardId",
                table: "OutputClips",
                column: "SceneBoardId",
                principalTable: "SceneBoards",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assets_LookbookSubjects_LookbookSubjectId",
                table: "Assets");

            migrationBuilder.DropForeignKey(
                name: "FK_Assets_SceneBoards_SceneBoardId",
                table: "Assets");

            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_LookbookSubjects_LookbookSubjectId",
                table: "Jobs");

            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_SceneBoards_SceneBoardId",
                table: "Jobs");

            migrationBuilder.DropForeignKey(
                name: "FK_OutputClips_LookbookSubjects_LookbookSubjectId",
                table: "OutputClips");

            migrationBuilder.DropForeignKey(
                name: "FK_OutputClips_SceneBoards_SceneBoardId",
                table: "OutputClips");

            migrationBuilder.DropTable(
                name: "LookbookSubjects");

            migrationBuilder.DropTable(
                name: "SceneBoards");

            migrationBuilder.DropIndex(
                name: "IX_OutputClips_LookbookSubjectId",
                table: "OutputClips");

            migrationBuilder.DropIndex(
                name: "IX_OutputClips_SceneBoardId",
                table: "OutputClips");

            migrationBuilder.DropIndex(
                name: "IX_Jobs_LookbookSubjectId",
                table: "Jobs");

            migrationBuilder.DropIndex(
                name: "IX_Jobs_SceneBoardId",
                table: "Jobs");

            migrationBuilder.DropIndex(
                name: "IX_Assets_LookbookSubjectId",
                table: "Assets");

            migrationBuilder.DropIndex(
                name: "IX_Assets_SceneBoardId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "LookbookSubjectId",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "SceneBoardId",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "ShotCode",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "LookbookSubjectId",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "SceneBoardId",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "ShotCode",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "LookbookSubjectId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "SceneBoardId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "ShotCode",
                table: "Assets");
        }
    }
}
