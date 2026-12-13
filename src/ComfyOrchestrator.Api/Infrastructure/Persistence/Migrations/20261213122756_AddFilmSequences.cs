using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFilmSequences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FilmSequences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SceneBoardId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    OutputProfile = table.Column<string>(type: "TEXT", nullable: false),
                    ScaleMode = table.Column<string>(type: "TEXT", nullable: false),
                    TargetFps = table.Column<double>(type: "REAL", nullable: false),
                    BurnInSlate = table.Column<bool>(type: "INTEGER", nullable: false),
                    PreferUpscaled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    OutputMp4Path = table.Column<string>(type: "TEXT", nullable: true),
                    ActualDurationSec = table.Column<double>(type: "REAL", nullable: true),
                    ErrorMessage = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FilmSequences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FilmSequences_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FilmSequences_SceneBoards_SceneBoardId",
                        column: x => x.SceneBoardId,
                        principalTable: "SceneBoards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "FilmSequenceShots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FilmSequenceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrderIndex = table.Column<int>(type: "INTEGER", nullable: false),
                    OutputClipId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ShotCode = table.Column<string>(type: "TEXT", nullable: true),
                    DirectorNote = table.Column<string>(type: "TEXT", nullable: true),
                    TrimStartSec = table.Column<double>(type: "REAL", nullable: false),
                    TrimEndSec = table.Column<double>(type: "REAL", nullable: false),
                    HoldDurationSec = table.Column<double>(type: "REAL", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FilmSequenceShots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FilmSequenceShots_FilmSequences_FilmSequenceId",
                        column: x => x.FilmSequenceId,
                        principalTable: "FilmSequences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FilmSequenceShots_OutputClips_OutputClipId",
                        column: x => x.OutputClipId,
                        principalTable: "OutputClips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FilmSequences_ProjectId_CreatedAt",
                table: "FilmSequences",
                columns: new[] { "ProjectId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FilmSequences_SceneBoardId",
                table: "FilmSequences",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_FilmSequenceShots_FilmSequenceId_OrderIndex",
                table: "FilmSequenceShots",
                columns: new[] { "FilmSequenceId", "OrderIndex" });

            migrationBuilder.CreateIndex(
                name: "IX_FilmSequenceShots_OutputClipId",
                table: "FilmSequenceShots",
                column: "OutputClipId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FilmSequenceShots");

            migrationBuilder.DropTable(
                name: "FilmSequences");
        }
    }
}
