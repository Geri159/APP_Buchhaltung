using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class PauschaleStunden : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Pauschal",
                table: "Zeiteintraege",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PauschalRechnungId",
                table: "Zeiteintraege",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Zeiteintraege_PauschalRechnungId",
                table: "Zeiteintraege",
                column: "PauschalRechnungId");

            migrationBuilder.AddForeignKey(
                name: "FK_Zeiteintraege_Rechnungen_PauschalRechnungId",
                table: "Zeiteintraege",
                column: "PauschalRechnungId",
                principalTable: "Rechnungen",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Zeiteintraege_Rechnungen_PauschalRechnungId",
                table: "Zeiteintraege");

            migrationBuilder.DropIndex(
                name: "IX_Zeiteintraege_PauschalRechnungId",
                table: "Zeiteintraege");

            migrationBuilder.DropColumn(
                name: "Pauschal",
                table: "Zeiteintraege");

            migrationBuilder.DropColumn(
                name: "PauschalRechnungId",
                table: "Zeiteintraege");
        }
    }
}
