using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dmc_software.Migrations
{
    /// <inheritdoc />
    public partial class AddAccessPasswordHash : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccessPasswordHash",
                table: "Shares",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccessPasswordHash",
                table: "Shares");
        }
    }
}
