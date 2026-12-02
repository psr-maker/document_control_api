using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dmc_software.Migrations
{
    /// <inheritdoc />
    public partial class changesharecolumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "SharedWithUserId",
                table: "Shares",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "AccessTokenHash",
                table: "Shares",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "RecipientEmail",
                table: "Shares",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccessTokenHash",
                table: "Shares");

            migrationBuilder.DropColumn(
                name: "RecipientEmail",
                table: "Shares");

            migrationBuilder.AlterColumn<int>(
                name: "SharedWithUserId",
                table: "Shares",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
