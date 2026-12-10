using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Certificates.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class CourseDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DetailsAr",
                table: "CertificateTypes",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DetailsEn",
                table: "CertificateTypes",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CourseDetailsAr",
                table: "Certificates",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CourseDetailsEn",
                table: "Certificates",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DetailsAr",
                table: "CertificateTypes");

            migrationBuilder.DropColumn(
                name: "DetailsEn",
                table: "CertificateTypes");

            migrationBuilder.DropColumn(
                name: "CourseDetailsAr",
                table: "Certificates");

            migrationBuilder.DropColumn(
                name: "CourseDetailsEn",
                table: "Certificates");
        }
    }
}
