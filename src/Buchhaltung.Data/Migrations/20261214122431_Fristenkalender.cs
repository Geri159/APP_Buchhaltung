using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class Fristenkalender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Fristen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Jahr = table.Column<int>(type: "int", nullable: false),
                    Art = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Bezeichnung = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Stichtag = table.Column<DateOnly>(type: "date", nullable: false),
                    Faellig = table.Column<DateOnly>(type: "date", nullable: false),
                    Betrag = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Notiz = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Erledigt = table.Column<DateOnly>(type: "date", nullable: true),
                    ErledigtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ErinnertUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    VorAnlage = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Verworfen = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AngelegtAmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AngelegtVon = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fristen", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Fristen_Faellig",
                table: "Fristen",
                column: "Faellig");

            migrationBuilder.CreateIndex(
                name: "IX_Fristen_Jahr_Art",
                table: "Fristen",
                columns: new[] { "Jahr", "Art" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Fristen");
        }
    }
}
