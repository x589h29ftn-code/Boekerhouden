using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Boekerhouden.Administratie.Data.Migraties
{
    /// <summary>
    /// Row Level Security (beveiliging §4.2, §4.14): op elke tabel met een AdministratieId (behalve het
    /// lidmaatschap, het wijzigingslog en de lijst van verwijderde administraties, die zelf over toegang gaan) alleen de
    /// rijen van de administratie die de verbinding opgaf (<see cref="Rijbeveiliging"/>). FORCE: ook voor de eigenaar
    /// van de tabellen. Een nieuwe tabel krijgt dezelfde regel via <see cref="Rijbeveiligingsregels.Zet"/> in zijn eigen
    /// migratie; RijbeveiligingTests controleert dat geen tabel ontbreekt.
    /// </summary>
    public partial class Rijbeveiliging : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Rijbeveiligingsregels.ZetAlle);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Rijbeveiligingsregels.HaalAlleWeg);
        }
    }
}
