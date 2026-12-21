using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Boekerhouden.Administratie.Data.Migraties
{
    /// <summary>
    /// Dezelfde regels als in <see cref="Rijbeveiliging"/>, maar elke instelling één keer per query gelezen in plaats van
    /// voor elke rij (<see cref="Rijbeveiligingsregels.Voorwaarde"/>): het kantooroverzicht was er merkbaar trager door.
    /// </summary>
    public partial class RijbeveiligingSneller : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Rijbeveiligingsregels.ZetAlle);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // De regels zelf blijven gelijk; er is niets terug te zetten.
        }
    }
}
