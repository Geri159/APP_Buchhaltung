using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class Fahrtenbuch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Fahrten",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Datum = table.Column<DateOnly>(type: "date", nullable: false),
                    Von = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Nach = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Zweck = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Km = table.Column<decimal>(type: "decimal(8,1)", precision: 8, scale: 1, nullable: false),
                    HinUndZurueck = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    KundeId = table.Column<int>(type: "int", nullable: true),
                    AusgabeId = table.Column<int>(type: "int", nullable: true),
                    Verworfen = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AngelegtAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AngelegtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fahrten", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Fahrten_Ausgaben_AusgabeId",
                        column: x => x.AusgabeId,
                        principalTable: "Ausgaben",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Fahrten_Kunden_KundeId",
                        column: x => x.KundeId,
                        principalTable: "Kunden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Fahrten_AusgabeId",
                table: "Fahrten",
                column: "AusgabeId");

            migrationBuilder.CreateIndex(
                name: "IX_Fahrten_Datum",
                table: "Fahrten",
                column: "Datum");

            migrationBuilder.CreateIndex(
                name: "IX_Fahrten_KundeId",
                table: "Fahrten",
                column: "KundeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Fahrten");
        }
    }
}
