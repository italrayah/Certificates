using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Certificates.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class EmailSending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MailOuts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Token = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    ToAddress = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    CertificateCount = table.Column<int>(type: "int", nullable: false),
                    LinkBaseUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ImportBatchId = table.Column<int>(type: "int", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SentUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OpenCount = table.Column<int>(type: "int", nullable: false),
                    LastOpenedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MailOuts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MailOuts_ImportBatches_ImportBatchId",
                        column: x => x.ImportBatchId,
                        principalTable: "ImportBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MailOuts_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MailOutItems",
                columns: table => new
                {
                    MailOutId = table.Column<int>(type: "int", nullable: false),
                    CertificateId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MailOutItems", x => new { x.MailOutId, x.CertificateId });
                    table.ForeignKey(
                        name: "FK_MailOutItems_Certificates_CertificateId",
                        column: x => x.CertificateId,
                        principalTable: "Certificates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MailOutItems_MailOuts_MailOutId",
                        column: x => x.MailOutId,
                        principalTable: "MailOuts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MailOutItems_CertificateId",
                table: "MailOutItems",
                column: "CertificateId");

            migrationBuilder.CreateIndex(
                name: "IX_MailOuts_CreatedByUserId",
                table: "MailOuts",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_MailOuts_ImportBatchId",
                table: "MailOuts",
                column: "ImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_MailOuts_Status_NextAttemptUtc",
                table: "MailOuts",
                columns: new[] { "Status", "NextAttemptUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MailOuts_Token",
                table: "MailOuts",
                column: "Token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MailOutItems");

            migrationBuilder.DropTable(
                name: "MailOuts");
        }
    }
}
