using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dmc_software.Migrations
{
    /// <inheritdoc />
    public partial class AddExternalSharing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RevisionId",
                table: "Shares",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RevisionId",
                table: "Shares");
        }
    }
}
