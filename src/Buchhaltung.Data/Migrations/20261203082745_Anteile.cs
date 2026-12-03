using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class Anteile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Anteilsvorlagen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Bezeichnung = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Kategorie = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Art = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Prozent = table.Column<decimal>(type: "decimal(7,4)", precision: 7, scale: 4, nullable: false),
                    Gesamtkosten = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Fixbetrag = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IntervallMonate = table.Column<int>(type: "int", nullable: false),
                    ErsteFaelligkeit = table.Column<DateOnly>(type: "date", nullable: false),
                    Ende = table.Column<DateOnly>(type: "date", nullable: true),
                    Begruendung = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Zahlungsweg = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Aktiv = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AngelegtAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AngelegtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Anteilsvorlagen", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Anteilsstichtage",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    VorlageId = table.Column<int>(type: "int", nullable: false),
                    Stichtag = table.Column<DateOnly>(type: "date", nullable: false),
                    AusgabeId = table.Column<int>(type: "int", nullable: true),
                    Grund = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Von = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Anteilsstichtage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Anteilsstichtage_Anteilsvorlagen_VorlageId",
                        column: x => x.VorlageId,
                        principalTable: "Anteilsvorlagen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Anteilsstichtage_Ausgaben_AusgabeId",
                        column: x => x.AusgabeId,
                        principalTable: "Ausgaben",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Anteilsstichtage_AusgabeId",
                table: "Anteilsstichtage",
                column: "AusgabeId");

            migrationBuilder.CreateIndex(
                name: "IX_Anteilsstichtage_VorlageId_Stichtag",
                table: "Anteilsstichtage",
                columns: new[] { "VorlageId", "Stichtag" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Anteilsstichtage");

            migrationBuilder.DropTable(
                name: "Anteilsvorlagen");
        }
    }
}
