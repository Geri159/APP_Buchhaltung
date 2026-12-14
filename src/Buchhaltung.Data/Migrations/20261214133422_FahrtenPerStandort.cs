using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class FahrtenPerStandort : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "KmBerechnet",
                table: "Fahrten",
                type: "decimal(8,1)",
                precision: 8,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StandBeginn",
                table: "Fahrten",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StandEnde",
                table: "Fahrten",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LaufendeFahrten",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Benutzer = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AbfahrtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    StartBreite = table.Column<double>(type: "double", nullable: false),
                    StartLaenge = table.Column<double>(type: "double", nullable: false),
                    StartGenauigkeit = table.Column<double>(type: "double", nullable: true),
                    StartAnschrift = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    StandBeginn = table.Column<int>(type: "int", nullable: true),
                    StandEnde = table.Column<int>(type: "int", nullable: true),
                    AnkunftUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ZielBreite = table.Column<double>(type: "double", nullable: true),
                    ZielLaenge = table.Column<double>(type: "double", nullable: true),
                    ZielGenauigkeit = table.Column<double>(type: "double", nullable: true),
                    ZielAnschrift = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    KmBerechnet = table.Column<decimal>(type: "decimal(8,1)", precision: 8, scale: 1, nullable: true),
                    Route = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Hinweis = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LaufendeFahrten", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_LaufendeFahrten_Benutzer",
                table: "LaufendeFahrten",
                column: "Benutzer",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LaufendeFahrten");

            migrationBuilder.DropColumn(
                name: "KmBerechnet",
                table: "Fahrten");

            migrationBuilder.DropColumn(
                name: "StandBeginn",
                table: "Fahrten");

            migrationBuilder.DropColumn(
                name: "StandEnde",
                table: "Fahrten");
        }
    }
}
