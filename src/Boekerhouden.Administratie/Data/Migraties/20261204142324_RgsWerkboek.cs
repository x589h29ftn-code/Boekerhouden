using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Boekerhouden.Administratie.Data.Migraties
{
    /// <inheritdoc />
    public partial class RgsWerkboek : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RgsBestand",
                table: "Kantoorinstellingen",
                type: "character varying(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RgsIngelezenDoor",
                table: "Kantoorinstellingen",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RgsIngelezenOp",
                table: "Kantoorinstellingen",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RgsVersie",
                table: "Kantoorinstellingen",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Rgscodes",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Omschrijving = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Niveau = table.Column<int>(type: "integer", nullable: false),
                    Volgorde = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rgscodes", x => x.Code);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Rgscodes");

            migrationBuilder.DropColumn(
                name: "RgsBestand",
                table: "Kantoorinstellingen");

            migrationBuilder.DropColumn(
                name: "RgsIngelezenDoor",
                table: "Kantoorinstellingen");

            migrationBuilder.DropColumn(
                name: "RgsIngelezenOp",
                table: "Kantoorinstellingen");

            migrationBuilder.DropColumn(
                name: "RgsVersie",
                table: "Kantoorinstellingen");
        }
    }
}
