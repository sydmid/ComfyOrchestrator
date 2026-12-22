using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPipelineGraphs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PipelineGraphs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: true),
                    Scope = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    SceneBoardId = table.Column<Guid>(type: "TEXT", nullable: true),
                    MaterialKitId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReelDraftId = table.Column<Guid>(type: "TEXT", nullable: true),
                    FilmSequenceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    IsStarterPreset = table.Column<bool>(type: "INTEGER", nullable: false),
                    SchemaVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    GraphJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    DeletedAt = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PipelineGraphs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PipelineGraphs_FilmSequences_FilmSequenceId",
                        column: x => x.FilmSequenceId,
                        principalTable: "FilmSequences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PipelineGraphs_MaterialKits_MaterialKitId",
                        column: x => x.MaterialKitId,
                        principalTable: "MaterialKits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PipelineGraphs_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PipelineGraphs_ReelDrafts_ReelDraftId",
                        column: x => x.ReelDraftId,
                        principalTable: "ReelDrafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PipelineGraphs_SceneBoards_SceneBoardId",
                        column: x => x.SceneBoardId,
                        principalTable: "SceneBoards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PipelineRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PipelineGraphId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BatchId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Mode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    TargetNodeId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    GraphSnapshotJson = table.Column<string>(type: "TEXT", nullable: false),
                    ErrorSummary = table.Column<string>(type: "TEXT", nullable: true),
                    StartedAt = table.Column<string>(type: "TEXT", nullable: false),
                    CompletedAt = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PipelineRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PipelineRuns_Batches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "Batches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PipelineRuns_PipelineGraphs_PipelineGraphId",
                        column: x => x.PipelineGraphId,
                        principalTable: "PipelineGraphs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PipelineRuns_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PipelineNodeRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PipelineRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NodeId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    NodeType = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    TemplateId = table.Column<Guid>(type: "TEXT", nullable: true),
                    TemplateSha256 = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    InputHash = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OutputAssetId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OutputClipId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OutputsJson = table.Column<string>(type: "TEXT", nullable: false),
                    ProgressPct = table.Column<double>(type: "REAL", nullable: false),
                    ErrorMessage = table.Column<string>(type: "TEXT", nullable: true),
                    StartedAt = table.Column<string>(type: "TEXT", nullable: true),
                    CompletedAt = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PipelineNodeRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PipelineNodeRuns_Assets_OutputAssetId",
                        column: x => x.OutputAssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PipelineNodeRuns_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PipelineNodeRuns_OutputClips_OutputClipId",
                        column: x => x.OutputClipId,
                        principalTable: "OutputClips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PipelineNodeRuns_PipelineRuns_PipelineRunId",
                        column: x => x.PipelineRunId,
                        principalTable: "PipelineRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PipelineNodeRuns_WorkflowTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "WorkflowTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PipelineGraphs_FilmSequenceId",
                table: "PipelineGraphs",
                column: "FilmSequenceId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineGraphs_MaterialKitId",
                table: "PipelineGraphs",
                column: "MaterialKitId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineGraphs_ProjectId",
                table: "PipelineGraphs",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineGraphs_ReelDraftId",
                table: "PipelineGraphs",
                column: "ReelDraftId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineGraphs_SceneBoardId",
                table: "PipelineGraphs",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineGraphs_Scope_DeletedAt_UpdatedAt",
                table: "PipelineGraphs",
                columns: new[] { "Scope", "DeletedAt", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PipelineNodeRuns_InputHash_Status",
                table: "PipelineNodeRuns",
                columns: new[] { "InputHash", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_PipelineNodeRuns_JobId",
                table: "PipelineNodeRuns",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineNodeRuns_OutputAssetId",
                table: "PipelineNodeRuns",
                column: "OutputAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineNodeRuns_OutputClipId",
                table: "PipelineNodeRuns",
                column: "OutputClipId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineNodeRuns_PipelineRunId_NodeId",
                table: "PipelineNodeRuns",
                columns: new[] { "PipelineRunId", "NodeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PipelineNodeRuns_TemplateId",
                table: "PipelineNodeRuns",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineRuns_BatchId",
                table: "PipelineRuns",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineRuns_PipelineGraphId_CreatedAt",
                table: "PipelineRuns",
                columns: new[] { "PipelineGraphId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PipelineRuns_ProjectId",
                table: "PipelineRuns",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_PipelineRuns_Status_CreatedAt",
                table: "PipelineRuns",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PipelineNodeRuns");

            migrationBuilder.DropTable(
                name: "PipelineRuns");

            migrationBuilder.DropTable(
                name: "PipelineGraphs");
        }
    }
}
