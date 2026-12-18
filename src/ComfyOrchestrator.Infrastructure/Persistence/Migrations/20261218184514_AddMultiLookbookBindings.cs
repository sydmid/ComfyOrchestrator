using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComfyOrchestrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiLookbookBindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LookbookSubjectIdsJson",
                table: "OutputClips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LookbookSubjectIdsJson",
                table: "Jobs",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LookbookSubjectIdsJson",
                table: "OutputClips");

            migrationBuilder.DropColumn(
                name: "LookbookSubjectIdsJson",
                table: "Jobs");
        }
    }
}
