using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Certificates.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class Branches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CertificateTypes_NameEn",
                table: "CertificateTypes");

            migrationBuilder.DropIndex(
                name: "IX_Certificates_Serial",
                table: "Certificates");

            migrationBuilder.AddColumn<int>(
                name: "BranchId",
                table: "Users",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BranchId",
                table: "MailOuts",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "BranchId",
                table: "ImportBatches",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "BranchId",
                table: "CertificateTypes",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "BranchId",
                table: "Certificates",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "PersonNameAr",
                table: "Certificates",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Branches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NameEn = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    NumberPrefix = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    Design = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Branches", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "Branches",
                columns: new[] { "Id", "CreatedUtc", "Design", "NameAr", "NameEn", "NumberPrefix" },
                values: new object[] { 1, new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), "TemplateB", "مدرسة الراية للسواقة", "Al Rayah Driving School", "RDSC" });

            // Everything issued so far belongs to Al Rayah (branch 1, the default above). Existing staff work in
            // branch 1; existing admins stay admins of all branches (no branch).
            migrationBuilder.Sql("UPDATE [Users] SET [BranchId] = 1 WHERE [IsAdmin] = 0;");

            migrationBuilder.CreateIndex(
                name: "IX_Users_BranchId",
                table: "Users",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_MailOuts_BranchId",
                table: "MailOuts",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportBatches_BranchId",
                table: "ImportBatches",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_CertificateTypes_BranchId_NameEn",
                table: "CertificateTypes",
                columns: new[] { "BranchId", "NameEn" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Certificates_BranchId_Serial",
                table: "Certificates",
                columns: new[] { "BranchId", "Serial" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Branches_NumberPrefix",
                table: "Branches",
                column: "NumberPrefix",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Certificates_Branches_BranchId",
                table: "Certificates",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CertificateTypes_Branches_BranchId",
                table: "CertificateTypes",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ImportBatches_Branches_BranchId",
                table: "ImportBatches",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MailOuts_Branches_BranchId",
                table: "MailOuts",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Users_Branches_BranchId",
                table: "Users",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Certificates_Branches_BranchId",
                table: "Certificates");

            migrationBuilder.DropForeignKey(
                name: "FK_CertificateTypes_Branches_BranchId",
                table: "CertificateTypes");

            migrationBuilder.DropForeignKey(
                name: "FK_ImportBatches_Branches_BranchId",
                table: "ImportBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_MailOuts_Branches_BranchId",
                table: "MailOuts");

            migrationBuilder.DropForeignKey(
                name: "FK_Users_Branches_BranchId",
                table: "Users");

            migrationBuilder.DropTable(
                name: "Branches");

            migrationBuilder.DropIndex(
                name: "IX_Users_BranchId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_MailOuts_BranchId",
                table: "MailOuts");

            migrationBuilder.DropIndex(
                name: "IX_ImportBatches_BranchId",
                table: "ImportBatches");

            migrationBuilder.DropIndex(
                name: "IX_CertificateTypes_BranchId_NameEn",
                table: "CertificateTypes");

            migrationBuilder.DropIndex(
                name: "IX_Certificates_BranchId_Serial",
                table: "Certificates");

            migrationBuilder.DropColumn(
                name: "BranchId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "BranchId",
                table: "MailOuts");

            migrationBuilder.DropColumn(
                name: "BranchId",
                table: "ImportBatches");

            migrationBuilder.DropColumn(
                name: "BranchId",
                table: "CertificateTypes");

            migrationBuilder.DropColumn(
                name: "BranchId",
                table: "Certificates");

            migrationBuilder.DropColumn(
                name: "PersonNameAr",
                table: "Certificates");

            migrationBuilder.CreateIndex(
                name: "IX_CertificateTypes_NameEn",
                table: "CertificateTypes",
                column: "NameEn",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Certificates_Serial",
                table: "Certificates",
                column: "Serial",
                unique: true);
        }
    }
}
