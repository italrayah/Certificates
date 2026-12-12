using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Certificates.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class CourseCodeNumbering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NumberCode",
                table: "CertificateTypes",
                type: "varchar(8)",
                unicode: false,
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumberStyle",
                table: "Branches",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Plain");

            migrationBuilder.UpdateData(
                table: "Branches",
                keyColumn: "Id",
                keyValue: 1,
                column: "NumberStyle",
                value: "Plain");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NumberCode",
                table: "CertificateTypes");

            migrationBuilder.DropColumn(
                name: "NumberStyle",
                table: "Branches");
        }
    }
}
