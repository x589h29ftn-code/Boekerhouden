using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Boekerhouden.Administratie.Data.Migraties
{
    /// <inheritdoc />
    public partial class Sessies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TijdelijkWachtwoordTot",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: true);

            // Een tijdelijk wachtwoord dat al is uitgegeven en nooit gebruikt, gold altijd; nu nog drie dagen.
            migrationBuilder.Sql("""UPDATE "AspNetUsers" SET "TijdelijkWachtwoordTot" = now() + interval '3 days' WHERE "MoetWachtwoordWijzigen";""");

            migrationBuilder.CreateTable(
                name: "Sessies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GebruikerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Begonnen = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LaatstActief = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Beeindigd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Apparaat = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Adres = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Land = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    Ongewoon = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sessies_AspNetUsers_GebruikerId",
                        column: x => x.GebruikerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sessies_GebruikerId",
                table: "Sessies",
                column: "GebruikerId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Sessies");

            migrationBuilder.DropColumn(
                name: "TijdelijkWachtwoordTot",
                table: "AspNetUsers");
        }
    }
}
