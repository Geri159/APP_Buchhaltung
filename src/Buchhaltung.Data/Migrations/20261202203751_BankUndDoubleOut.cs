using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class BankUndDoubleOut : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DoubleOutImporte",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Dateiname = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ZeitUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Von = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Gelesen = table.Column<int>(type: "int", nullable: false),
                    Neu = table.Column<int>(type: "int", nullable: false),
                    ZahlungErgaenzt = table.Column<int>(type: "int", nullable: false),
                    Unveraendert = table.Column<int>(type: "int", nullable: false),
                    Abweichungen = table.Column<int>(type: "int", nullable: false),
                    Meldungen = table.Column<string>(type: "varchar(8000)", maxLength: 8000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoubleOutImporte", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DoubleOutRechnungen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Nummer = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Art = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Datum = table.Column<DateOnly>(type: "date", nullable: false),
                    Kunde = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    KundeId = table.Column<int>(type: "int", nullable: true),
                    Land = table.Column<string>(type: "varchar(2)", maxLength: 2, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Uid = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Leistung = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    LeistungVon = table.Column<DateOnly>(type: "date", nullable: false),
                    LeistungBis = table.Column<DateOnly>(type: "date", nullable: false),
                    Netto = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Umsatzsteuer = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Brutto = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Steuerfall = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Stand = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ImportiertAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AktualisiertAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoubleOutRechnungen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DoubleOutRechnungen_Kunden_KundeId",
                        column: x => x.KundeId,
                        principalTable: "Kunden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DoubleOutZahlungen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Nummer = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Datum = table.Column<DateOnly>(type: "date", nullable: false),
                    Betrag = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Quelle = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AngelegtAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AngelegtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoubleOutZahlungen", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Kontoauszuege",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Dateiname = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Iban = table.Column<string>(type: "varchar(34)", maxLength: 34, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Von = table.Column<DateOnly>(type: "date", nullable: true),
                    Bis = table.Column<DateOnly>(type: "date", nullable: true),
                    Anfangssaldo = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Endsaldo = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    SaldoStimmt = table.Column<bool>(type: "tinyint(1)", nullable: true),
                    Buchungen = table.Column<int>(type: "int", nullable: false),
                    Neu = table.Column<int>(type: "int", nullable: false),
                    Doppelt = table.Column<int>(type: "int", nullable: false),
                    BelegId = table.Column<int>(type: "int", nullable: true),
                    EingelesenAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EingelesenVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Kontoauszuege", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Kontoauszuege_Belege_BelegId",
                        column: x => x.BelegId,
                        principalTable: "Belege",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Bankumsaetze",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Schluessel = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    KontoauszugId = table.Column<int>(type: "int", nullable: false),
                    Iban = table.Column<string>(type: "varchar(34)", maxLength: 34, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Buchungsdatum = table.Column<DateOnly>(type: "date", nullable: false),
                    Valuta = table.Column<DateOnly>(type: "date", nullable: true),
                    Betrag = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Waehrung = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Gegenpartei = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    GegenIban = table.Column<string>(type: "varchar(34)", maxLength: 34, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Verwendungszweck = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Referenz = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Storno = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Gebucht = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Stand = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Zuordnung = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Bezug = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AusgabeId = table.Column<int>(type: "int", nullable: true),
                    AusgabeNeu = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    BestaetigtAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    BestaetigtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bankumsaetze", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Bankumsaetze_Ausgaben_AusgabeId",
                        column: x => x.AusgabeId,
                        principalTable: "Ausgaben",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Bankumsaetze_Kontoauszuege_KontoauszugId",
                        column: x => x.KontoauszugId,
                        principalTable: "Kontoauszuege",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Bankumsaetze_AusgabeId",
                table: "Bankumsaetze",
                column: "AusgabeId");

            migrationBuilder.CreateIndex(
                name: "IX_Bankumsaetze_Buchungsdatum",
                table: "Bankumsaetze",
                column: "Buchungsdatum");

            migrationBuilder.CreateIndex(
                name: "IX_Bankumsaetze_KontoauszugId",
                table: "Bankumsaetze",
                column: "KontoauszugId");

            migrationBuilder.CreateIndex(
                name: "IX_Bankumsaetze_Schluessel",
                table: "Bankumsaetze",
                column: "Schluessel",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DoubleOutRechnungen_KundeId",
                table: "DoubleOutRechnungen",
                column: "KundeId");

            migrationBuilder.CreateIndex(
                name: "IX_DoubleOutRechnungen_Nummer",
                table: "DoubleOutRechnungen",
                column: "Nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DoubleOutZahlungen_Nummer",
                table: "DoubleOutZahlungen",
                column: "Nummer");

            migrationBuilder.CreateIndex(
                name: "IX_Kontoauszuege_BelegId",
                table: "Kontoauszuege",
                column: "BelegId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Bankumsaetze");

            migrationBuilder.DropTable(
                name: "DoubleOutImporte");

            migrationBuilder.DropTable(
                name: "DoubleOutRechnungen");

            migrationBuilder.DropTable(
                name: "DoubleOutZahlungen");

            migrationBuilder.DropTable(
                name: "Kontoauszuege");
        }
    }
}
