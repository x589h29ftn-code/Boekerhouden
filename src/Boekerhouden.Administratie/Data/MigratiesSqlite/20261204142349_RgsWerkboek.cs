using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Boekerhouden.Administratie.Data.MigratiesSqlite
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
                type: "TEXT",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RgsIngelezenDoor",
                table: "Kantoorinstellingen",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "RgsIngelezenOp",
                table: "Kantoorinstellingen",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RgsVersie",
                table: "Kantoorinstellingen",
                type: "TEXT",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Rgscodes",
                columns: table => new
                {
                    Code = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Omschrijving = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Niveau = table.Column<int>(type: "INTEGER", nullable: false),
                    Volgorde = table.Column<int>(type: "INTEGER", nullable: false)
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

            migrationBuilder.Sql("ALTER TABLE \"Kantoorinstellingen\" DROP COLUMN \"RgsBestand\";");

            migrationBuilder.Sql("ALTER TABLE \"Kantoorinstellingen\" DROP COLUMN \"RgsIngelezenDoor\";");

            migrationBuilder.Sql("ALTER TABLE \"Kantoorinstellingen\" DROP COLUMN \"RgsIngelezenOp\";");

            migrationBuilder.Sql("ALTER TABLE \"Kantoorinstellingen\" DROP COLUMN \"RgsVersie\";");
        }
    }
}
