using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutputClipMediaType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MediaType",
                table: "OutputClips",
                type: "TEXT",
                nullable: false,
                defaultValue: "Video");

            migrationBuilder.AddColumn<string>(
                name: "MimeType",
                table: "OutputClips",
                type: "TEXT",
                nullable: false,
                defaultValue: "video/mp4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MediaType",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "MimeType",
                table: "OutputClips");
        }
    }
}
