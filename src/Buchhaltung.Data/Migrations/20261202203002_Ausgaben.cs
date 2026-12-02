using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class Ausgaben : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Belege",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Datei = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Dateiname = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Typ = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Groesse = table.Column<long>(type: "bigint", nullable: false),
                    Pruefsumme = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    HochgeladenAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    HochgeladenVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Belege", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Anlagen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Nummer = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Bezeichnung = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    InBetriebAb = table.Column<DateOnly>(type: "date", nullable: false),
                    Anschaffungskosten = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NutzungsdauerJahre = table.Column<int>(type: "int", nullable: false),
                    AusgeschiedenAm = table.Column<DateOnly>(type: "date", nullable: true),
                    AusscheidenGrund = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    BelegId = table.Column<int>(type: "int", nullable: true),
                    AngelegtAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AngelegtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Anlagen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Anlagen_Belege_BelegId",
                        column: x => x.BelegId,
                        principalTable: "Belege",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Ausgaben",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Text = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Kategorie = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Rechnungsdatum = table.Column<DateOnly>(type: "date", nullable: true),
                    Bezahlt = table.Column<DateOnly>(type: "date", nullable: false),
                    Betrag = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Zahlungsweg = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RegelmaessigWiederkehrend = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    WirtschaftlichesJahr = table.Column<int>(type: "int", nullable: true),
                    BelegId = table.Column<int>(type: "int", nullable: true),
                    AnlageId = table.Column<int>(type: "int", nullable: true),
                    GegenbuchungZuId = table.Column<int>(type: "int", nullable: true),
                    Bankschluessel = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Notiz = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AngelegtAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AngelegtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ausgaben", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Ausgaben_Anlagen_AnlageId",
                        column: x => x.AnlageId,
                        principalTable: "Anlagen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ausgaben_Ausgaben_GegenbuchungZuId",
                        column: x => x.GegenbuchungZuId,
                        principalTable: "Ausgaben",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ausgaben_Belege_BelegId",
                        column: x => x.BelegId,
                        principalTable: "Belege",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Anlagen_BelegId",
                table: "Anlagen",
                column: "BelegId");

            migrationBuilder.CreateIndex(
                name: "IX_Anlagen_Nummer",
                table: "Anlagen",
                column: "Nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ausgaben_AnlageId",
                table: "Ausgaben",
                column: "AnlageId");

            migrationBuilder.CreateIndex(
                name: "IX_Ausgaben_BelegId",
                table: "Ausgaben",
                column: "BelegId");

            migrationBuilder.CreateIndex(
                name: "IX_Ausgaben_Bezahlt",
                table: "Ausgaben",
                column: "Bezahlt");

            migrationBuilder.CreateIndex(
                name: "IX_Ausgaben_GegenbuchungZuId",
                table: "Ausgaben",
                column: "GegenbuchungZuId");

            migrationBuilder.CreateIndex(
                name: "IX_Belege_Datei",
                table: "Belege",
                column: "Datei",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Belege_Pruefsumme",
                table: "Belege",
                column: "Pruefsumme");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Ausgaben");

            migrationBuilder.DropTable(
                name: "Anlagen");

            migrationBuilder.DropTable(
                name: "Belege");
        }
    }
}
