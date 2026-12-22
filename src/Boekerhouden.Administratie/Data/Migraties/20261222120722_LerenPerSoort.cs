using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Boekerhouden.Administratie.Data.Migraties
{
    /// <inheritdoc />
    public partial class LerenPerSoort : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "Woorden",
                table: "Leerkeuzes",
                type: "text[]",
                nullable: true);

            // De standaard wordt drie gelijke keuzes (was twee). Wie een ander aantal koos, houdt dat; twee was de
            // standaard en is niet te onderscheiden van een eigen keuze. Per administratie blijft alles zoals het was.
            migrationBuilder.Sql("""UPDATE "Kantoorinstellingen" SET "DrempelAutomatisch" = 3 WHERE "DrempelAutomatisch" = 2;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Woorden",
                table: "Leerkeuzes");
        }
    }
}
