using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dmc_software.Migrations
{
    /// <inheritdoc />
    public partial class AddCurrentPublishedRevisionId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CurrentPublishedRevisionId",
                table: "Documents",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CurrentPublishedRevisionId",
                table: "Documents");
        }
    }
}
