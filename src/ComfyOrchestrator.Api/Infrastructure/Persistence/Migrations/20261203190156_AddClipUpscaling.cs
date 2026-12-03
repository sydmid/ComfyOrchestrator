using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClipUpscaling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceClipIdForUpscale",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpscaleJobId",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpscaleStatus",
                table: "OutputClips",
                type: "TEXT",
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "UpscaledFilePath",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UpscaledHeight",
                table: "OutputClips",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UpscaledWidth",
                table: "OutputClips",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceClipIdForUpscale",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpscaleJobId",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UpscaleStatus",
                table: "Jobs",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "UpscaledFilePath",
                table: "Jobs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UpscaledHeight",
                table: "Jobs",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UpscaledWidth",
                table: "Jobs",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SourceClipIdForUpscale",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "UpscaleJobId",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "UpscaleStatus",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "UpscaledFilePath",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "UpscaledHeight",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "UpscaledWidth",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "SourceClipIdForUpscale",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "UpscaleJobId",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "UpscaleStatus",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "UpscaledFilePath",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "UpscaledHeight",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "UpscaledWidth",
                table: "Jobs");
        }
    }
}
