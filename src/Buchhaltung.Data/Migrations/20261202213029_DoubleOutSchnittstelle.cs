using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buchhaltung.Data.Migrations
{
    /// <inheritdoc />
    public partial class DoubleOutSchnittstelle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DoubleOutId",
                table: "DoubleOutZahlungen",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "BelegId",
                table: "DoubleOutRechnungen",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Faellig",
                table: "DoubleOutRechnungen",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InhaltBelegId",
                table: "DoubleOutRechnungen",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Pruefsumme",
                table: "DoubleOutRechnungen",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "StandUtc",
                table: "DoubleOutImporte",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DoubleOutZahlungen_DoubleOutId",
                table: "DoubleOutZahlungen",
                column: "DoubleOutId");

            migrationBuilder.CreateIndex(
                name: "IX_DoubleOutRechnungen_BelegId",
                table: "DoubleOutRechnungen",
                column: "BelegId");

            migrationBuilder.CreateIndex(
                name: "IX_DoubleOutRechnungen_InhaltBelegId",
                table: "DoubleOutRechnungen",
                column: "InhaltBelegId");

            migrationBuilder.AddForeignKey(
                name: "FK_DoubleOutRechnungen_Belege_BelegId",
                table: "DoubleOutRechnungen",
                column: "BelegId",
                principalTable: "Belege",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DoubleOutRechnungen_Belege_InhaltBelegId",
                table: "DoubleOutRechnungen",
                column: "InhaltBelegId",
                principalTable: "Belege",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DoubleOutRechnungen_Belege_BelegId",
                table: "DoubleOutRechnungen");

            migrationBuilder.DropForeignKey(
                name: "FK_DoubleOutRechnungen_Belege_InhaltBelegId",
                table: "DoubleOutRechnungen");

            migrationBuilder.DropIndex(
                name: "IX_DoubleOutZahlungen_DoubleOutId",
                table: "DoubleOutZahlungen");

            migrationBuilder.DropIndex(
                name: "IX_DoubleOutRechnungen_BelegId",
                table: "DoubleOutRechnungen");

            migrationBuilder.DropIndex(
                name: "IX_DoubleOutRechnungen_InhaltBelegId",
                table: "DoubleOutRechnungen");

            migrationBuilder.DropColumn(
                name: "DoubleOutId",
                table: "DoubleOutZahlungen");

            migrationBuilder.DropColumn(
                name: "BelegId",
                table: "DoubleOutRechnungen");

            migrationBuilder.DropColumn(
                name: "Faellig",
                table: "DoubleOutRechnungen");

            migrationBuilder.DropColumn(
                name: "InhaltBelegId",
                table: "DoubleOutRechnungen");

            migrationBuilder.DropColumn(
                name: "Pruefsumme",
                table: "DoubleOutRechnungen");

            migrationBuilder.DropColumn(
                name: "StandUtc",
                table: "DoubleOutImporte");
        }
    }
}
