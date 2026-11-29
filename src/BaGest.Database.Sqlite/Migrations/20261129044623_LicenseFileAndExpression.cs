using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BaGest.Database.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class LicenseFileAndExpression : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LicenseExpression",
                table: "Packages",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LicenseFile",
                table: "Packages",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LicenseExpression",
                table: "Packages");

            migrationBuilder.DropColumn(
                name: "LicenseFile",
                table: "Packages");
        }
    }
}
