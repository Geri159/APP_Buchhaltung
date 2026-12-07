using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class RechnungsversandUndPostfach : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Postfach",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    MessageId = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    EingangUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Von = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    VonName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Betreff = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Auszug = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AndereAnhaenge = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Stand = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Notiz = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    EingelesenAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ErledigtAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ErledigtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Postfach", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Rechnungsversand",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    RechnungId = table.Column<int>(type: "int", nullable: false),
                    ZeitUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    An = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    UmgeleitetAn = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Betreff = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Text = table.Column<string>(type: "varchar(5000)", maxLength: 5000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PdfPruefsumme = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Ok = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Fehler = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Von = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rechnungsversand", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Rechnungsversand_Rechnungen_RechnungId",
                        column: x => x.RechnungId,
                        principalTable: "Rechnungen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Postfachanhaenge",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    PostfachmailId = table.Column<int>(type: "int", nullable: false),
                    Dateiname = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Typ = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Groesse = table.Column<long>(type: "bigint", nullable: false),
                    Datei = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Pruefsumme = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AusgabeId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Postfachanhaenge", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Postfachanhaenge_Ausgaben_AusgabeId",
                        column: x => x.AusgabeId,
                        principalTable: "Ausgaben",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Postfachanhaenge_Postfach_PostfachmailId",
                        column: x => x.PostfachmailId,
                        principalTable: "Postfach",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Postfach_MessageId",
                table: "Postfach",
                column: "MessageId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Postfach_Stand_EingangUtc",
                table: "Postfach",
                columns: new[] { "Stand", "EingangUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Postfachanhaenge_AusgabeId",
                table: "Postfachanhaenge",
                column: "AusgabeId");

            migrationBuilder.CreateIndex(
                name: "IX_Postfachanhaenge_Datei",
                table: "Postfachanhaenge",
                column: "Datei",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Postfachanhaenge_PostfachmailId",
                table: "Postfachanhaenge",
                column: "PostfachmailId");

            migrationBuilder.CreateIndex(
                name: "IX_Postfachanhaenge_Pruefsumme",
                table: "Postfachanhaenge",
                column: "Pruefsumme");

            migrationBuilder.CreateIndex(
                name: "IX_Rechnungsversand_RechnungId",
                table: "Rechnungsversand",
                column: "RechnungId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Postfachanhaenge");

            migrationBuilder.DropTable(
                name: "Rechnungsversand");

            migrationBuilder.DropTable(
                name: "Postfach");
        }
    }
}
