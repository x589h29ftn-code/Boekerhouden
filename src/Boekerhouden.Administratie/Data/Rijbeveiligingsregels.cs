namespace Boekerhouden.Administratie.Data;

/// <summary>De SQL van de rijbeveiliging in PostgreSQL (<see cref="Rijbeveiliging"/>), voor de migraties.</summary>
public static class Rijbeveiligingsregels
{
    /// <summary>Tabellen met een AdministratieId die zelf over toegang gaan en dus niet per administratie te zien zijn.</summary>
    public static readonly IReadOnlyList<string> Uitgezonderd = ["Lidmaatschappen", "AuditRegels", "VerwijderdeAdministraties"];

    /// <summary>Wie wat mag zien: de geopende administratie, een van de administraties van het overzicht, of een systeemtaak.</summary>
    /// <remarks>
    /// Elke instelling in een eigen SELECT: PostgreSQL leest hem dan één keer per query en niet voor elke rij. Zonder dat
    /// werd de lijst van het kantooroverzicht bij elke rij opnieuw ontleed (ruim een seconde bij 200.000 posten).
    /// </remarks>
    public const string Voorwaarde =
        "(SELECT current_setting('" + Rijbeveiliging.Systeemtaak + "', true)) = 'aan' " +
        "OR \"AdministratieId\" = (SELECT NULLIF(current_setting('" + Rijbeveiliging.Instelling + "', true), '')::uuid) " +
        "OR \"AdministratieId\" = ANY ((SELECT string_to_array(NULLIF(current_setting('" + Rijbeveiliging.Lijst + "', true), ''), ',')::uuid[])::uuid[])";

    /// <summary>De regel op één tabel (voor de migratie van een nieuwe tabel).</summary>
    public static string Zet(string tabel) =>
        $"""
        ALTER TABLE "{tabel}" ENABLE ROW LEVEL SECURITY;
        ALTER TABLE "{tabel}" FORCE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS per_administratie ON "{tabel}";
        CREATE POLICY per_administratie ON "{tabel}" USING ({Voorwaarde}) WITH CHECK ({Voorwaarde});
        """;

    /// <summary>De regel op alle tabellen met een AdministratieId, behalve <see cref="Uitgezonderd"/>.</summary>
    public static string ZetAlle =>
        $"""
        DO $$
        DECLARE t text;
        BEGIN
          FOR t IN SELECT c.table_name FROM information_schema.columns c
                   JOIN information_schema.tables b ON b.table_schema = c.table_schema AND b.table_name = c.table_name AND b.table_type = 'BASE TABLE'
                   WHERE c.table_schema = current_schema() AND c.column_name = 'AdministratieId'
                     AND c.table_name NOT IN ({string.Join(", ", Uitgezonderd.Select(u => $"'{u}'"))})
          LOOP
            EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
            EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
            EXECUTE format('DROP POLICY IF EXISTS per_administratie ON %I', t);
            EXECUTE format('CREATE POLICY per_administratie ON %I USING ({Voorwaarde.Replace("'", "''", StringComparison.Ordinal)}) WITH CHECK ({Voorwaarde.Replace("'", "''", StringComparison.Ordinal)})', t);
          END LOOP;
        END $$;
        """;

    public const string HaalAlleWeg =
        """
        DO $$
        DECLARE t text;
        BEGIN
          FOR t IN SELECT tablename FROM pg_policies WHERE schemaname = current_schema() AND policyname = 'per_administratie'
          LOOP
            EXECUTE format('DROP POLICY per_administratie ON %I', t);
            EXECUTE format('ALTER TABLE %I NO FORCE ROW LEVEL SECURITY', t);
            EXECUTE format('ALTER TABLE %I DISABLE ROW LEVEL SECURITY', t);
          END LOOP;
        END $$;
        """;
}
