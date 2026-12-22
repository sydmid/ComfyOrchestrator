using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Infrastructure.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class InitialPostgres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConnectionEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    Detail = table.Column<string>(type: "text", nullable: false),
                    LatencyMs = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConnectionEvents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MaterialKits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NameEn = table.Column<string>(type: "text", nullable: false),
                    NameFa = table.Column<string>(type: "text", nullable: false),
                    Slug = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, defaultValue: "Other"),
                    PreferredRecipeId = table.Column<string>(type: "text", nullable: true),
                    SellingPointsJson = table.Column<string>(type: "text", nullable: false),
                    HookClaimFa = table.Column<string>(type: "text", nullable: true),
                    DurabilityClaimFa = table.Column<string>(type: "text", nullable: true),
                    UseCaseClaimFa = table.Column<string>(type: "text", nullable: true),
                    LuxuryClaimFa = table.Column<string>(type: "text", nullable: true),
                    ComparisonClaimFa = table.Column<string>(type: "text", nullable: true),
                    CtaTextFa = table.Column<string>(type: "text", nullable: true),
                    DefaultAspectRatio = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialKits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Projects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ArchivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Projects", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReelRecipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    StepsJson = table.Column<string>(type: "text", nullable: false, defaultValue: "[]"),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsSystem = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReelRecipes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Settings",
                columns: table => new
                {
                    Key = table.Column<string>(type: "text", nullable: false),
                    Value = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settings", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "Tags",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "NOCASE"),
                    Color = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tags", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TaxonomyItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Domain = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    GroupKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LegacyName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    LegacyIntId = table.Column<int>(type: "integer", nullable: true),
                    DisplayNameEn = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    DisplayNameFa = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    ShortLabel = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    BadgeColor = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsSystem = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    MetadataJson = table.Column<string>(type: "text", nullable: false, defaultValue: "{}"),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxonomyItems", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WorkflowTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    WorkflowJson = table.Column<string>(type: "text", nullable: false),
                    WorkflowSha256 = table.Column<string>(type: "text", nullable: false),
                    DescriptorJson = table.Column<string>(type: "text", nullable: false),
                    DescriptorSchemaVersion = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReelDrafts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialKitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    TargetDurationSec = table.Column<double>(type: "double precision", nullable: false),
                    FarsiWordsPerSec = table.Column<double>(type: "double precision", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    OutputMp4Path = table.Column<string>(type: "text", nullable: true),
                    CueSheetJsonPath = table.Column<string>(type: "text", nullable: true),
                    ElevenLabsPromptPath = table.Column<string>(type: "text", nullable: true),
                    ActualDurationSec = table.Column<double>(type: "double precision", nullable: true),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
                name: "Collections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Collections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Collections_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PromptPresets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    PackKey = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Key = table.Column<string>(type: "text", nullable: false),
                    Label = table.Column<string>(type: "text", nullable: false),
                    PromptFragment = table.Column<string>(type: "text", nullable: false),
                    CameraMetaJson = table.Column<string>(type: "text", nullable: true),
                    IsBuiltIn = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromptPresets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromptPresets_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "SceneBoards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    SceneNumber = table.Column<string>(type: "text", nullable: false),
                    Slug = table.Column<string>(type: "text", nullable: false),
                    Synopsis = table.Column<string>(type: "text", nullable: true),
                    LocationNotes = table.Column<string>(type: "text", nullable: true),
                    TimeOfDay = table.Column<string>(type: "text", nullable: true),
                    MoodPaletteNotes = table.Column<string>(type: "text", nullable: true),
                    DefaultOutputProfile = table.Column<string>(type: "text", nullable: false),
                    TargetFps = table.Column<double>(type: "double precision", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
                name: "Batches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    MatrixJson = table.Column<string>(type: "text", nullable: false),
                    JobCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Batches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Batches_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Batches_WorkflowTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "WorkflowTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FilmSequences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    SceneBoardId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "text", nullable: false),
                    OutputProfile = table.Column<string>(type: "text", nullable: false),
                    ScaleMode = table.Column<string>(type: "text", nullable: false),
                    TargetFps = table.Column<double>(type: "double precision", nullable: false),
                    BurnInSlate = table.Column<bool>(type: "boolean", nullable: false),
                    PreferUpscaled = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    OutputMp4Path = table.Column<string>(type: "text", nullable: true),
                    ActualDurationSec = table.Column<double>(type: "double precision", nullable: true),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
                name: "AssetRemoteCopies",
                columns: table => new
                {
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServerKey = table.Column<string>(type: "text", nullable: false),
                    RemoteName = table.Column<string>(type: "text", nullable: false),
                    RemoteSubfolder = table.Column<string>(type: "text", nullable: false),
                    RemoteType = table.Column<string>(type: "text", nullable: false),
                    Transfer = table.Column<string>(type: "text", nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetRemoteCopies", x => new { x.AssetId, x.ServerKey });
                });

            migrationBuilder.CreateTable(
                name: "Assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    MediaType = table.Column<string>(type: "text", nullable: false),
                    OriginalFileName = table.Column<string>(type: "text", nullable: false),
                    StoragePath = table.Column<string>(type: "text", nullable: false),
                    Sha256 = table.Column<string>(type: "text", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    MimeType = table.Column<string>(type: "text", nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: true),
                    Height = table.Column<int>(type: "integer", nullable: true),
                    DurationMs = table.Column<int>(type: "integer", nullable: true),
                    Fps = table.Column<double>(type: "double precision", nullable: true),
                    HasAudio = table.Column<bool>(type: "boolean", nullable: true),
                    AudioChannels = table.Column<int>(type: "integer", nullable: true),
                    ProbeJson = table.Column<string>(type: "text", nullable: true),
                    ThumbPath = table.Column<string>(type: "text", nullable: true),
                    Origin = table.Column<string>(type: "text", nullable: false),
                    DerivedFromClipId = table.Column<Guid>(type: "uuid", nullable: true),
                    DerivedFromAssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    DerivedAtMs = table.Column<int>(type: "integer", nullable: true),
                    Label = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MaterialKitId = table.Column<Guid>(type: "uuid", nullable: true),
                    SuggestedArchetype = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsReusableMotionRef = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    SceneBoardId = table.Column<Guid>(type: "uuid", nullable: true),
                    LookbookSubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    ShotCode = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Assets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Assets_Assets_DerivedFromAssetId",
                        column: x => x.DerivedFromAssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Assets_MaterialKits_MaterialKitId",
                        column: x => x.MaterialKitId,
                        principalTable: "MaterialKits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Assets_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Assets_SceneBoards_SceneBoardId",
                        column: x => x.SceneBoardId,
                        principalTable: "SceneBoards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "AssetTags",
                columns: table => new
                {
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    TagId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetTags", x => new { x.AssetId, x.TagId });
                    table.ForeignKey(
                        name: "FK_AssetTags_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssetTags_Tags_TagId",
                        column: x => x.TagId,
                        principalTable: "Tags",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LookbookSubjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    SceneBoardId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Slug = table.Column<string>(type: "text", nullable: false),
                    PromptAnchorText = table.Column<string>(type: "text", nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    PrimaryReferenceAssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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

            migrationBuilder.CreateTable(
                name: "ClipTags",
                columns: table => new
                {
                    ClipId = table.Column<Guid>(type: "uuid", nullable: false),
                    TagId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClipTags", x => new { x.ClipId, x.TagId });
                    table.ForeignKey(
                        name: "FK_ClipTags_Tags_TagId",
                        column: x => x.TagId,
                        principalTable: "Tags",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CollectionClips",
                columns: table => new
                {
                    CollectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClipId = table.Column<Guid>(type: "uuid", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CollectionClips", x => new { x.CollectionId, x.ClipId });
                    table.ForeignKey(
                        name: "FK_CollectionClips_Collections_CollectionId",
                        column: x => x.CollectionId,
                        principalTable: "Collections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FilmSequenceShots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FilmSequenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderIndex = table.Column<int>(type: "integer", nullable: false),
                    OutputClipId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShotCode = table.Column<string>(type: "text", nullable: true),
                    DirectorNote = table.Column<string>(type: "text", nullable: true),
                    TrimStartSec = table.Column<double>(type: "double precision", nullable: false),
                    TrimEndSec = table.Column<double>(type: "double precision", nullable: false),
                    HoldDurationSec = table.Column<double>(type: "double precision", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
                });

            migrationBuilder.CreateTable(
                name: "JobAssets",
                columns: table => new
                {
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "text", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobAssets", x => new { x.JobId, x.Role, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_JobAssets_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptNo = table.Column<int>(type: "integer", nullable: false),
                    ServerKey = table.Column<string>(type: "text", nullable: false),
                    ClientId = table.Column<string>(type: "text", nullable: false),
                    PromptId = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    ResolvedWorkflowJson = table.Column<string>(type: "text", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    QueueWaitMs = table.Column<long>(type: "bigint", nullable: true),
                    ExecMs = table.Column<long>(type: "bigint", nullable: true),
                    PeakVramBytes = table.Column<long>(type: "bigint", nullable: true),
                    NodeErrorsJson = table.Column<string>(type: "text", nullable: true),
                    ErrorType = table.Column<string>(type: "text", nullable: true),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    TracebackTrunc = table.Column<string>(type: "text", nullable: true),
                    HistoryJson = table.Column<string>(type: "text", nullable: true),
                    ComfyVersion = table.Column<string>(type: "text", nullable: true),
                    FreeCalled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParamsJson = table.Column<string>(type: "text", nullable: false),
                    Label = table.Column<string>(type: "text", nullable: true),
                    State = table.Column<string>(type: "text", nullable: false),
                    QueueOrder = table.Column<long>(type: "bigint", nullable: false),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    MaxAttempts = table.Column<int>(type: "integer", nullable: false),
                    CancelRequested = table.Column<bool>(type: "boolean", nullable: false),
                    ParentClipId = table.Column<Guid>(type: "uuid", nullable: true),
                    FailureKind = table.Column<string>(type: "text", nullable: true),
                    LastError = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MaterialKitId = table.Column<Guid>(type: "uuid", nullable: true),
                    ShotArchetype = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    VisualCueSummary = table.Column<string>(type: "text", nullable: true),
                    UpscaledFilePath = table.Column<string>(type: "text", nullable: true),
                    UpscaledWidth = table.Column<int>(type: "integer", nullable: true),
                    UpscaledHeight = table.Column<int>(type: "integer", nullable: true),
                    UpscaleStatus = table.Column<int>(type: "integer", nullable: false),
                    UpscaleJobId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceClipIdForUpscale = table.Column<Guid>(type: "uuid", nullable: true),
                    PresetKeysJson = table.Column<string>(type: "text", nullable: true),
                    CameraMetaJson = table.Column<string>(type: "text", nullable: true),
                    SceneBoardId = table.Column<Guid>(type: "uuid", nullable: true),
                    LookbookSubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    LookbookSubjectIdsJson = table.Column<string>(type: "text", nullable: true),
                    ShotCode = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Jobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Jobs_Batches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "Batches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Jobs_LookbookSubjects_LookbookSubjectId",
                        column: x => x.LookbookSubjectId,
                        principalTable: "LookbookSubjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Jobs_MaterialKits_MaterialKitId",
                        column: x => x.MaterialKitId,
                        principalTable: "MaterialKits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Jobs_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Jobs_SceneBoards_SceneBoardId",
                        column: x => x.SceneBoardId,
                        principalTable: "SceneBoards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Jobs_WorkflowTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "WorkflowTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OutputClips",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    JobRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PublishedUrl = table.Column<string>(type: "text", nullable: true),
                    StoragePath = table.Column<string>(type: "text", nullable: false),
                    PosterPath = table.Column<string>(type: "text", nullable: false),
                    MediaType = table.Column<string>(type: "text", nullable: false, defaultValue: "Video"),
                    MimeType = table.Column<string>(type: "text", nullable: false, defaultValue: "video/mp4"),
                    Sha256 = table.Column<string>(type: "text", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    DurationMs = table.Column<int>(type: "integer", nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: false),
                    Height = table.Column<int>(type: "integer", nullable: false),
                    Fps = table.Column<double>(type: "double precision", nullable: false),
                    VideoCodec = table.Column<string>(type: "text", nullable: false),
                    HasAudio = table.Column<bool>(type: "boolean", nullable: false),
                    AudioCodec = table.Column<string>(type: "text", nullable: true),
                    AudioChannels = table.Column<int>(type: "integer", nullable: true),
                    ProbeJson = table.Column<string>(type: "text", nullable: false),
                    Prompt = table.Column<string>(type: "text", nullable: false),
                    Seed = table.Column<long>(type: "bigint", nullable: true),
                    TemplateKey = table.Column<string>(type: "text", nullable: false),
                    TemplateVersion = table.Column<int>(type: "integer", nullable: false),
                    SourceFile = table.Column<string>(type: "text", nullable: false),
                    ParentClipId = table.Column<Guid>(type: "uuid", nullable: true),
                    IngestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MaterialKitId = table.Column<Guid>(type: "uuid", nullable: true),
                    ShotArchetype = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    VisualCueSummary = table.Column<string>(type: "text", nullable: true),
                    UpscaledFilePath = table.Column<string>(type: "text", nullable: true),
                    UpscaledWidth = table.Column<int>(type: "integer", nullable: true),
                    UpscaledHeight = table.Column<int>(type: "integer", nullable: true),
                    UpscaleStatus = table.Column<string>(type: "text", nullable: false, defaultValue: "None"),
                    UpscaleJobId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceClipIdForUpscale = table.Column<Guid>(type: "uuid", nullable: true),
                    PresetKeysJson = table.Column<string>(type: "text", nullable: true),
                    CameraMetaJson = table.Column<string>(type: "text", nullable: true),
                    SceneBoardId = table.Column<Guid>(type: "uuid", nullable: true),
                    LookbookSubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    LookbookSubjectIdsJson = table.Column<string>(type: "text", nullable: true),
                    ShotCode = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutputClips", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OutputClips_JobRuns_JobRunId",
                        column: x => x.JobRunId,
                        principalTable: "JobRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutputClips_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutputClips_LookbookSubjects_LookbookSubjectId",
                        column: x => x.LookbookSubjectId,
                        principalTable: "LookbookSubjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_OutputClips_MaterialKits_MaterialKitId",
                        column: x => x.MaterialKitId,
                        principalTable: "MaterialKits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_OutputClips_OutputClips_ParentClipId",
                        column: x => x.ParentClipId,
                        principalTable: "OutputClips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_OutputClips_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OutputClips_SceneBoards_SceneBoardId",
                        column: x => x.SceneBoardId,
                        principalTable: "SceneBoards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ReelSlots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReelDraftId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderIndex = table.Column<int>(type: "integer", nullable: false),
                    OutputClipId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShotArchetype = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TrimStartSec = table.Column<double>(type: "double precision", nullable: false),
                    TrimEndSec = table.Column<double>(type: "double precision", nullable: false),
                    VisualCueOverride = table.Column<string>(type: "text", nullable: true),
                    SellingPointIndex = table.Column<int>(type: "integer", nullable: true)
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
                name: "IX_Assets_DerivedFromAssetId",
                table: "Assets",
                column: "DerivedFromAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_DerivedFromClipId",
                table: "Assets",
                column: "DerivedFromClipId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_LookbookSubjectId",
                table: "Assets",
                column: "LookbookSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_MaterialKitId",
                table: "Assets",
                column: "MaterialKitId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_MediaType_CreatedAt",
                table: "Assets",
                columns: new[] { "MediaType", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Assets_ProjectId",
                table: "Assets",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_SceneBoardId",
                table: "Assets",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_Sha256",
                table: "Assets",
                column: "Sha256",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssetTags_TagId",
                table: "AssetTags",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_Batches_ProjectId",
                table: "Batches",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Batches_TemplateId",
                table: "Batches",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_ClipTags_TagId",
                table: "ClipTags",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_CollectionClips_ClipId",
                table: "CollectionClips",
                column: "ClipId");

            migrationBuilder.CreateIndex(
                name: "IX_Collections_ProjectId_Name",
                table: "Collections",
                columns: new[] { "ProjectId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConnectionEvents_At",
                table: "ConnectionEvents",
                column: "At");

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

            migrationBuilder.CreateIndex(
                name: "IX_JobAssets_AssetId",
                table: "JobAssets",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_JobRuns_JobId_AttemptNo",
                table: "JobRuns",
                columns: new[] { "JobId", "AttemptNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobRuns_PromptId",
                table: "JobRuns",
                column: "PromptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_BatchId",
                table: "Jobs",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_LookbookSubjectId",
                table: "Jobs",
                column: "LookbookSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_MaterialKitId",
                table: "Jobs",
                column: "MaterialKitId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_ParentClipId",
                table: "Jobs",
                column: "ParentClipId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_ProjectId",
                table: "Jobs",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_SceneBoardId",
                table: "Jobs",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_State_QueueOrder",
                table: "Jobs",
                columns: new[] { "State", "QueueOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_TemplateId",
                table: "Jobs",
                column: "TemplateId");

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
                name: "IX_MaterialKits_Slug",
                table: "MaterialKits",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_IngestedAt_Id",
                table: "OutputClips",
                columns: new[] { "IngestedAt", "Id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_JobId",
                table: "OutputClips",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_JobRunId",
                table: "OutputClips",
                column: "JobRunId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_LookbookSubjectId",
                table: "OutputClips",
                column: "LookbookSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_MaterialKitId_ShotArchetype",
                table: "OutputClips",
                columns: new[] { "MaterialKitId", "ShotArchetype" });

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_ParentClipId",
                table: "OutputClips",
                column: "ParentClipId");

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_ProjectId_IngestedAt",
                table: "OutputClips",
                columns: new[] { "ProjectId", "IngestedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_SceneBoardId",
                table: "OutputClips",
                column: "SceneBoardId");

            migrationBuilder.CreateIndex(
                name: "IX_OutputClips_Status_IngestedAt",
                table: "OutputClips",
                columns: new[] { "Status", "IngestedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PromptPresets_Category_Key",
                table: "PromptPresets",
                columns: new[] { "Category", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PromptPresets_ProjectId",
                table: "PromptPresets",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ReelDrafts_MaterialKitId_CreatedAt",
                table: "ReelDrafts",
                columns: new[] { "MaterialKitId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReelRecipes_Slug",
                table: "ReelRecipes",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReelSlots_OutputClipId",
                table: "ReelSlots",
                column: "OutputClipId");

            migrationBuilder.CreateIndex(
                name: "IX_ReelSlots_ReelDraftId_OrderIndex",
                table: "ReelSlots",
                columns: new[] { "ReelDraftId", "OrderIndex" });

            migrationBuilder.CreateIndex(
                name: "IX_SceneBoards_ProjectId",
                table: "SceneBoards",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_SceneBoards_Slug",
                table: "SceneBoards",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tags_Name",
                table: "Tags",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyItems_Domain_GroupKey_SortOrder",
                table: "TaxonomyItems",
                columns: new[] { "Domain", "GroupKey", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyItems_GroupKey_Code",
                table: "TaxonomyItems",
                columns: new[] { "GroupKey", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowTemplates_Key_Version",
                table: "WorkflowTemplates",
                columns: new[] { "Key", "Version" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AssetRemoteCopies_Assets_AssetId",
                table: "AssetRemoteCopies",
                column: "AssetId",
                principalTable: "Assets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_LookbookSubjects_LookbookSubjectId",
                table: "Assets",
                column: "LookbookSubjectId",
                principalTable: "LookbookSubjects",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_OutputClips_DerivedFromClipId",
                table: "Assets",
                column: "DerivedFromClipId",
                principalTable: "OutputClips",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ClipTags_OutputClips_ClipId",
                table: "ClipTags",
                column: "ClipId",
                principalTable: "OutputClips",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CollectionClips_OutputClips_ClipId",
                table: "CollectionClips",
                column: "ClipId",
                principalTable: "OutputClips",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_FilmSequenceShots_OutputClips_OutputClipId",
                table: "FilmSequenceShots",
                column: "OutputClipId",
                principalTable: "OutputClips",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_JobAssets_Jobs_JobId",
                table: "JobAssets",
                column: "JobId",
                principalTable: "Jobs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_JobRuns_Jobs_JobId",
                table: "JobRuns",
                column: "JobId",
                principalTable: "Jobs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Jobs_OutputClips_ParentClipId",
                table: "Jobs",
                column: "ParentClipId",
                principalTable: "OutputClips",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LookbookSubjects_Assets_PrimaryReferenceAssetId",
                table: "LookbookSubjects");

            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_LookbookSubjects_LookbookSubjectId",
                table: "Jobs");

            migrationBuilder.DropForeignKey(
                name: "FK_OutputClips_LookbookSubjects_LookbookSubjectId",
                table: "OutputClips");

            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_MaterialKits_MaterialKitId",
                table: "Jobs");

            migrationBuilder.DropForeignKey(
                name: "FK_OutputClips_MaterialKits_MaterialKitId",
                table: "OutputClips");

            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_OutputClips_ParentClipId",
                table: "Jobs");

            migrationBuilder.DropTable(
                name: "AssetRemoteCopies");

            migrationBuilder.DropTable(
                name: "AssetTags");

            migrationBuilder.DropTable(
                name: "ClipTags");

            migrationBuilder.DropTable(
                name: "CollectionClips");

            migrationBuilder.DropTable(
                name: "ConnectionEvents");

            migrationBuilder.DropTable(
                name: "FilmSequenceShots");

            migrationBuilder.DropTable(
                name: "JobAssets");

            migrationBuilder.DropTable(
                name: "PromptPresets");

            migrationBuilder.DropTable(
                name: "ReelRecipes");

            migrationBuilder.DropTable(
                name: "ReelSlots");

            migrationBuilder.DropTable(
                name: "Settings");

            migrationBuilder.DropTable(
                name: "TaxonomyItems");

            migrationBuilder.DropTable(
                name: "Tags");

            migrationBuilder.DropTable(
                name: "Collections");

            migrationBuilder.DropTable(
                name: "FilmSequences");

            migrationBuilder.DropTable(
                name: "ReelDrafts");

            migrationBuilder.DropTable(
                name: "Assets");

            migrationBuilder.DropTable(
                name: "LookbookSubjects");

            migrationBuilder.DropTable(
                name: "MaterialKits");

            migrationBuilder.DropTable(
                name: "OutputClips");

            migrationBuilder.DropTable(
                name: "JobRuns");

            migrationBuilder.DropTable(
                name: "Jobs");

            migrationBuilder.DropTable(
                name: "Batches");

            migrationBuilder.DropTable(
                name: "SceneBoards");

            migrationBuilder.DropTable(
                name: "WorkflowTemplates");

            migrationBuilder.DropTable(
                name: "Projects");
        }
    }
}
