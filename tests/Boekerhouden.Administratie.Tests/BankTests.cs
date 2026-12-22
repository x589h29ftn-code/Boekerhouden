using System.Text;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Regels;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De bank in de app (plakje A8): het verzonnen ING-afschrift van maart 2026 met drie mutaties (Belnet € 25,00 met
/// factuurnummer, J. de Vries € 1.210 ontvangen, Kantoorhandel Jansen € 199,65 betaald) en de e-factuur van Belnet.
/// </summary>
public sealed class BankTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private const string EigenIban = "NL20INGB0001234567";

    /// <summary>Het afschrift; met <paramref name="belnet"/> een ander bedrag voor Belnet, met <paramref name="april"/> een maand later.</summary>
    internal static MemoryStream Afschrift(string belnet = "25,00", bool april = false, string? eindsaldo = null)
    {
        var tekst = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fictief", "administratie", "ing-2026-03.mt940"));
        var eind = 5985.35m + 25m - decimal.Parse(belnet, new System.Globalization.CultureInfo("nl-NL"));
        tekst = tekst.Replace("D000000000025,00", $"D{belnet.PadLeft(15, '0')}", StringComparison.Ordinal)
            .Replace("C260331EUR000000005985,35", $"C260331EUR{eindsaldo ?? eind.ToString("0.00", new System.Globalization.CultureInfo("nl-NL")).PadLeft(15, '0')}", StringComparison.Ordinal);
        if (april)
        {
            tekst = tekst.Replace("C260301EUR000000005000,00", "C260401EUR000000006000,00", StringComparison.Ordinal)
                .Replace("C260331EUR", "C260430EUR", StringComparison.Ordinal)
                .Replace(":20:P260331000000001", ":20:P260430000000001", StringComparison.Ordinal)
                .Replace("2603020302", "2604020402", StringComparison.Ordinal)
                .Replace("2603050305", "2604050405", StringComparison.Ordinal)
                .Replace("2603200320", "2604200420", StringComparison.Ordinal)
                .Replace(":62F:C260430EUR000000005985,35", ":62F:C260430EUR000000006985,35", StringComparison.Ordinal);
        }

        return new MemoryStream(Encoding.Latin1.GetBytes(tekst));
    }

    /// <summary>De factuur BN-2026-0311 van Belnet (€ 24,99), geboekt; zonder IBAN als <paramref name="metIban"/> onwaar is.</summary>
    private Task BoekBelnet(Uitvoerder wie, Guid id, bool metIban = true) => BoekBelnet(wie, id, "BN-2026-0311", "2026-03-01", metIban);

    /// <summary>Een factuur van Belnet (€ 24,99) met dit nummer en deze datum, geboekt (de relatie de eerste keer nieuw).</summary>
    private async Task BoekBelnet(Uitvoerder wie, Guid id, string nummer, string datum, bool metIban = true)
    {
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet(nummer, datum)), $"{nummer}.xml", null);
        if (gelezen.IsGeboekt)
        {
            return;
        }

        var verwerking = (await inkoop.Verwerking(wie, id, gelezen.DocumentId!.Value))!;
        var bekend = verwerking.Relaties.FirstOrDefault(r => r.Naam == "Belnet B.V.");
        var nieuw = bekend is null ? new NieuweRelatie("Belnet B.V.", metIban ? verwerking.Herkend!.Iban : null, null, null) : null;
        var dag = DateOnly.Parse(datum, System.Globalization.CultureInfo.InvariantCulture);
        var uitkomst = await inkoop.Boek(wie, id, gelezen.DocumentId.Value, new Factuurinvoer(bekend?.Code, nieuw, nummer, dag, dag.AddDays(14), "Abonnement",
            [new Boekhouding.Facturen.Factuurregel("Abonnement", "4310", "I21", 20.65m, 4.34m)]));
        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
    }

    [Fact]
    public async Task Inlezen_koppelt_het_bankdagboek_en_slaat_dezelfde_mutaties_een_tweede_keer_over()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();

        var eerste = await bank.Lees(wie, id, Afschrift(), "ing.mt940");
        Assert.True(eerste.IsGelukt, string.Join("; ", eerste.Fouten));
        Assert.Equal((1, 3, 0, 0), (eerste.Waarde!.Afschriften, eerste.Waarde.Nieuw, eerste.Waarde.Dubbel, eerste.Waarde.Automatisch));
        Assert.Empty(eerste.Waarde.Meldingen);

        var tweede = await bank.Lees(wie, id, Afschrift(), "ing-nog-eens.mt940");
        Assert.Equal((0, 3), (tweede.Waarde!.Nieuw, tweede.Waarde.Dubbel));

        var lijst = await bank.Lijst(wie, id);
        Assert.Equal(3, lijst.Count);
        Assert.All(lijst, m => Assert.Equal(("BNK", Banktransactiestatus.TeVerwerken), (m.Dagboek, m.Status)));
        Assert.Contains(lijst, m => m.Bedrag == 1210m && m.TegenNaam == "J. de Vries");
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        Assert.Equal(EigenIban, (await db.Dagboeken.SingleAsync(d => d.Code == "BNK")).Iban);
        Assert.Contains(EigenIban, (await db.Administraties.SingleAsync(a => a.Id == id)).Ibans);
        Assert.Equal(1, await db.Afschriften.CountAsync());
    }

    /// <summary>
    /// Een eerste jaarbestand (nog geen regels of geleerde keuzes) met meer dan duizend mutaties te verwerken: de lijst
    /// toont ze allemaal, ook de oudste, net als de zijbalk. Eerder vielen de oudste weg (alleen de nieuwste duizend).
    /// </summary>
    [Fact]
    public async Task Te_verwerken_staan_er_allemaal_in_ook_meer_dan_duizend()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        var aantal = BankDienst.RecentGeboekt + 10;
        var mutaties = Enumerable.Range(0, aantal)
            .Select(i => new Boekhouding.Bank.Bankmutatie(new DateOnly(2026, 1, 2).AddDays(i / 4), -(10m + i), $"Pinbetaling {i}", null, $"Winkel {i % 50}")).ToList();
        var afschrift = new Boekhouding.Bank.Bankafschrift(EigenIban, "2026", "EUR", new(2026, 1, 1), 0m, mutaties[^1].Datum, mutaties.Sum(m => m.Bedrag), mutaties);
        var gelezen = await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(Boekhouding.Bank.Mt940Schrijver.Schrijf(afschrift))), "2026.mt940");
        Assert.True(gelezen.IsGelukt, string.Join("; ", gelezen.Fouten));
        Assert.Equal((aantal, 0), (gelezen.Waarde!.Nieuw, gelezen.Waarde.Automatisch));

        var lijst = await bank.Lijst(wie, id);
        Assert.Equal(aantal, lijst.Count);
        Assert.Equal((mutaties[^1].Datum, new DateOnly(2026, 1, 2)), (lijst[0].Datum, lijst[^1].Datum));
        Assert.Equal(aantal, (await bank.Lijst(wie, id, ookGeboekt: true)).Count);
        Assert.Equal(aantal, (await app.Dienst<KantooroverzichtDienst>().Aantallen(wie, id)).Bank);

        // Van wat geboekt is alleen de laatste duizend; te verwerken blijven er allemaal bij.
        var oudste = lijst.OrderBy(m => m.Datum).Take(20).Select(m => m.Id).ToList();
        var geboekt = await bank.OpRekening(wie, id, oudste, "4300", null);
        Assert.True(geboekt.IsGelukt, string.Join("; ", geboekt.Fouten));
        Assert.Equal(aantal - 20, (await bank.Lijst(wie, id)).Count);
        var metGeboekt = await bank.Lijst(wie, id, ookGeboekt: true);
        Assert.Equal(aantal, metGeboekt.Count);
        Assert.Equal(20, metGeboekt.Count(m => m.Status == Banktransactiestatus.Geboekt));
    }

    /// <summary>Een verzonnen CAMT.053 met een afschrift per dag (zoals een bank het per week levert), op dagen zonder mutaties ook.</summary>
    private static MemoryStream Dagafschriften(params (int Dag, decimal Begin, decimal Eind, decimal? Incasso)[] dagen)
    {
        static string B(decimal bedrag) => bedrag.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        var stmts = string.Concat(dagen.Select(d => $"""
            <Stmt><Id>S{d.Dag}</Id><ElctrncSeqNb>{d.Dag}</ElctrncSeqNb><Acct><Id><IBAN>{EigenIban}</IBAN></Id><Ccy>EUR</Ccy></Acct>
            <Bal><Tp><CdOrPrtry><Cd>PRCD</Cd></CdOrPrtry></Tp><Amt Ccy="EUR">{B(d.Begin)}</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-11-{d.Dag - 1:00}</Dt></Dt></Bal>
            <Bal><Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy="EUR">{B(d.Begin)}</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-11-{d.Dag:00}</Dt></Dt></Bal>
            <Bal><Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp><Amt Ccy="EUR">{B(d.Eind)}</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-11-{d.Dag:00}</Dt></Dt></Bal>
            {(d.Incasso is { } bedrag ? $"""
                <Ntry><Amt Ccy="EUR">{B(bedrag)}</Amt><CdtDbtInd>DBIT</CdtDbtInd><BookgDt><Dt>2026-11-{d.Dag:00}</Dt></BookgDt><NtryDtls><TxDtls>
                <Refs><EndToEndId>INC-{d.Dag}</EndToEndId></Refs><RltdPties><Cdtr><Pty><Nm>Kabel en Internet B.V.</Nm></Pty></Cdtr>
                <CdtrAcct><Id><IBAN>NL63TRIO0212345678</IBAN></Id></CdtrAcct></RltdPties><RmtInf><Ustrd>Klantnummer 123</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry>
                """ : null)}
            </Stmt>
            """));
        return new MemoryStream(Encoding.UTF8.GetBytes($"""<?xml version="1.0" encoding="UTF-8"?><Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.08"><BkToCstmrStmt>{stmts}</BkToCstmrStmt></Document>"""));
    }

    [Fact]
    public async Task Een_camt_met_een_afschrift_per_dag_wordt_een_afschrift_over_de_hele_week()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        (int, decimal, decimal, decimal?)[] week = [(10, 791.11m, 791.11m, null), (11, 791.11m, 791.11m, null), (16, 791.11m, 726.74m, 64.37m), (17, 726.74m, 726.74m, null)];

        var eerste = await bank.Lees(wie, id, Dagafschriften(week), "camt.xml");
        Assert.True(eerste.IsGelukt, string.Join("; ", eerste.Fouten));
        Assert.Equal((4, 1), (eerste.Waarde!.Afschriften, eerste.Waarde.Nieuw));
        Assert.Equal(-64.37m, Assert.Single(await bank.Lijst(wie, id)).Bedrag);

        // Nog een keer: niets nieuws, en geen tweede afschrift.
        Assert.Equal((0, 1), ((await bank.Lees(wie, id, Dagafschriften(week), "camt-2.xml")).Waarde!.Nieuw, (await bank.Lees(wie, id, Dagafschriften(week), "camt-3.xml")).Waarde!.Dubbel));

        // De week erna zonder mutaties: alleen de stand van de rekening, één keer.
        Assert.True((await bank.Lees(wie, id, Dagafschriften((18, 726.74m, 726.74m, null), (19, 726.74m, 726.74m, null)), "leeg.xml")).IsGelukt);
        Assert.True((await bank.Lees(wie, id, Dagafschriften((18, 726.74m, 726.74m, null), (19, 726.74m, 726.74m, null)), "leeg-2.xml")).IsGelukt);

        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        var afschriften = await db.Afschriften.AsNoTracking().OrderBy(a => a.Einddatum).ToListAsync();
        Assert.Equal(2, afschriften.Count);
        Assert.Equal((new DateOnly(2026, 11, 10), 791.11m, new DateOnly(2026, 11, 17), 726.74m, "10-17"),
            (afschriften[0].Begindatum, afschriften[0].Beginsaldo, afschriften[0].Einddatum, afschriften[0].Eindsaldo, afschriften[0].Nummer));
        Assert.Equal((new DateOnly(2026, 11, 18), new DateOnly(2026, 11, 19), null), (afschriften[1].Begindatum, afschriften[1].Einddatum, afschriften[1].Melding));
    }

    [Fact]
    public async Task Meerdere_bankrekeningen_elk_met_een_eigen_dagboek_stand_en_beginstand()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        const string Spaar = "NL91ABNA0417164300";

        // Een tweede rekening: dagboek, grootboekrekening en IBAN; het IBAN komt bij de eigen rekeningen.
        var toegevoegd = await bank.VoegBankToe(wie, id, "spa", "Spaarrekening", "nl91 abna 0417 1643 00", "1110");
        Assert.True(toegevoegd.IsGelukt, string.Join("; ", toegevoegd.Fouten));
        Assert.Equal("SPA", toegevoegd.Waarde);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.DagboekToegevoegd && r.Onderwerp == "SPA Spaarrekening");

        // Fouten: bestaande code, rekening of IBAN al in gebruik, geen balansrekening, ongeldig IBAN.
        Assert.Contains("bestaat al", string.Join(" ", (await bank.VoegBankToe(wie, id, "SPA", "Nog een", null, "1000")).Fouten), StringComparison.Ordinal);
        Assert.Contains("hoort al bij dagboek SPA", string.Join(" ", (await bank.VoegBankToe(wie, id, "SPA2", "Nog een", null, "1110")).Fouten), StringComparison.Ordinal);
        Assert.Contains("hoort al bij dagboek SPA", string.Join(" ", (await bank.VoegBankToe(wie, id, "SPA3", "Nog een", Spaar, "1000")).Fouten), StringComparison.Ordinal);
        Assert.Contains("geen balansrekening", string.Join(" ", (await bank.VoegBankToe(wie, id, "SPA4", "Nog een", null, "4300")).Fouten), StringComparison.Ordinal);
        Assert.Contains("geen geldig IBAN", string.Join(" ", (await bank.VoegBankToe(wie, id, "SPA5", "Nog een", "NL00XXXX1", "1000")).Fouten), StringComparison.Ordinal);

        // Afschriften van beide rekeningen in één keer: elk in zijn eigen dagboek.
        Assert.True((await bank.Lees(wie, id, Afschrift(), "ing.mt940")).IsGelukt);
        var spaar = Dagafschriften((10, 100m, 100m, null), (16, 100m, 35.63m, 64.37m));
        var xml = Encoding.UTF8.GetString(spaar.ToArray()).Replace(EigenIban, Spaar, StringComparison.Ordinal);
        var gelezen = await bank.Lees(wie, id, new MemoryStream(Encoding.UTF8.GetBytes(xml)), "spaar.xml");
        Assert.True(gelezen.IsGelukt, string.Join("; ", gelezen.Fouten));

        // Beide rekeningen staan nu bij de eigen rekeningen.
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen))
        {
            Assert.Equal([EigenIban, Spaar], (await db.Administraties.SingleAsync(a => a.Id == id)).Ibans.Order());
        }

        var lijst = await bank.Lijst(wie, id);
        Assert.Equal(3, lijst.Count(m => m.Dagboek == "BNK"));
        Assert.Equal(-64.37m, Assert.Single(lijst, m => m.Dagboek == "SPA").Bedrag);

        var stand = (await bank.Stand(wie, id)).ToDictionary(b => b.Dagboek);
        Assert.Equal(["BNK", "SPA"], stand.Keys.Order());
        Assert.Equal((Spaar, "1110", 1, new DateOnly(2026, 11, 16), 35.63m), (stand["SPA"].Iban, stand["SPA"].Rekening, stand["SPA"].TeVerwerken, stand["SPA"].Tot, stand["SPA"].Saldo));
        // Nog geen beginbalans en niets geboekt: de beginstand (0) wijkt 100 af van het afschrift, het eind 35,63.
        Assert.Equal((new DateOnly(2026, 11, 10), 100m, 0m, -100m), (stand["SPA"].Van, stand["SPA"].Beginsaldo, stand["SPA"].BeginGrootboek, stand["SPA"].Beginverschil));
        Assert.Equal((0m, -35.63m), (stand["SPA"].Grootboek, stand["SPA"].Verschil));

        // Met de beginstand in het grootboek sluit het begin aan.
        Assert.True((await app.Dienst<GrootboekDienst>().Boek(wie, id, new Boekhouding.Grootboek.Journaalpost("MEM", "2026-0001", new(2026, 1, 1), "Beginstand spaarrekening",
            [new("1110", 100m), new("0500", -100m)]))).IsGelukt);
        stand = (await bank.Stand(wie, id)).ToDictionary(b => b.Dagboek);
        Assert.Equal((100m, 0m, 64.37m), (stand["SPA"].BeginGrootboek, stand["SPA"].Beginverschil, stand["SPA"].Verschil));
        Assert.Equal(3, stand["BNK"].TeVerwerken);

        // Aanpassen: de naam altijd; het IBAN niet meer na ingelezen mutaties, de rekening niet na een boeking.
        Assert.True((await bank.WijzigBank(wie, id, "SPA", "Spaarrekening ABN", Spaar, "1110")).IsGelukt);
        Assert.Equal("Spaarrekening ABN", (await bank.Stand(wie, id)).Single(b => b.Dagboek == "SPA").Naam);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.DagboekGewijzigd && r.Details == "naam Spaarrekening → Spaarrekening ABN");
        Assert.Contains("al mutaties", string.Join(" ", (await bank.WijzigBank(wie, id, "SPA", "Spaarrekening ABN", null, "1110")).Fouten), StringComparison.Ordinal);
        Assert.True((await bank.VoegBankToe(wie, id, "DEP", "Deposito", null, "1400")).IsGelukt);
        Assert.True((await bank.WijzigBank(wie, id, "DEP", "Deposito", "NL02ABNA0123456789", "0700")).IsGelukt);
        Assert.Equal(("NL02ABNA0123456789", "0700"), (await bank.Stand(wie, id)).Single(b => b.Dagboek == "DEP") is var dep ? (dep.Iban, dep.Rekening) : default);
        Assert.Contains("hoort al bij dagboek BNK", string.Join(" ", (await bank.WijzigBank(wie, id, "DEP", "Deposito", null, "1100")).Fouten), StringComparison.Ordinal);
        // Geen rekening meegegeven: de rekening blijft staan.
        Assert.True((await bank.WijzigBank(wie, id, "DEP", "Deposito ING", "NL02ABNA0123456789", "")).IsGelukt);
        Assert.Equal(("Deposito ING", "0700"), (await bank.Stand(wie, id)).Single(b => b.Dagboek == "DEP") is var dep2 ? (dep2.Naam, dep2.Rekening) : default);
        Assert.Contains("bestaat niet", string.Join(" ", (await bank.WijzigBank(wie, id, "MEM", "Memo", null, "1000")).Fouten), StringComparison.Ordinal);

        // Alleen het kantoor voegt een bankrekening toe of past hem aan.
        var ondernemer = await app.Gebruiker("Olga Ondernemer");
        await app.Dienst<AdministratieDienst>().ZetLid(id, ondernemer.Id!.Value, Lidmaatschapsrol.Ondernemer, wie);
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.VoegBankToe(ondernemer, id, "BNK9", "Privé", null, "1000"));
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.WijzigBank(ondernemer, id, "SPA", "Anders", Spaar, "1110"));
        Assert.Equal(3, (await bank.Stand(ondernemer, id)).Count);
        var buiten = await app.Gebruiker("Bas Buiten");
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.Stand(buiten, id));
    }

    [Fact]
    public async Task Een_langer_camt_zonder_nieuwe_mutaties_werkt_de_stand_bij()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        Assert.True((await bank.Lees(wie, id, Dagafschriften((10, 100m, 100m, null), (11, 100m, 90m, 10m)), "1.xml")).IsGelukt);

        // Dezelfde dagen en nog vier dagen zonder mutaties: niets nieuws, maar het afschrift loopt nu tot de 15e.
        var langer = Dagafschriften((10, 100m, 100m, null), (11, 100m, 90m, 10m), (12, 90m, 90m, null), (13, 90m, 90m, null), (14, 90m, 90m, null), (15, 90m, 90m, null));
        var uitkomst = await bank.Lees(wie, id, langer, "2.xml");

        Assert.Equal((0, 1), (uitkomst.Waarde!.Nieuw, uitkomst.Waarde.Dubbel));
        Assert.Equal(new DateOnly(2026, 11, 15), Assert.Single(await bank.Stand(wie, id)).Tot);
    }

    [Fact]
    public async Task Bankrekeningen_krijgen_de_functie_bank_en_de_eigen_rekening_is_geen_tegenrekening()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        var grootboek = app.Dienst<GrootboekDienst>();

        Assert.True((await bank.VoegBankToe(wie, id, "SPA", "Spaarrekening", null, "1110")).IsGelukt);
        Assert.Equal(Boekhouding.Grootboek.Rekeningfunctie.Bank, (await grootboek.Schema(wie, id)).Zoek("1110")!.Functie);
        Assert.Contains("al de rekening", string.Join(" ", (await bank.VoegBankToe(wie, id, "BTW", "Fout", null, "1500")).Fouten), StringComparison.Ordinal);

        // Twee bankdagboeken zonder IBAN: het pakket kiest niet zelf waar een nieuw IBAN heen gaat, en koppelt niets.
        var twijfel = await bank.Lees(wie, id, Afschrift(), "ing.mt940");
        Assert.False(twijfel.IsGelukt);
        Assert.Contains("BNK, SPA", twijfel.Fouten[0], StringComparison.Ordinal);
        Assert.All(await bank.Stand(wie, id), b => Assert.Null(b.Iban));

        // Het IBAN bij het juiste dagboek gezet: dan gaat het goed, en de bank zelf is geen tegenrekening.
        Assert.True((await bank.WijzigBank(wie, id, "BNK", "Bank", EigenIban, "1100")).IsGelukt);
        Assert.True((await bank.Lees(wie, id, Afschrift(), "ing.mt940")).IsGelukt);
        var jansen = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -199.65m);
        Assert.Contains("rekening van deze bank zelf", string.Join(" ", (await bank.OpRekening(wie, id, [jansen.Id], "1100", null)).Fouten), StringComparison.Ordinal);
        Assert.Contains("rekening van deze bank zelf", (await bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("1100", null, 199.65m)])).Fouten[0], StringComparison.Ordinal);

        // Een overboeking naar de eigen spaarrekening mag wel.
        Assert.True((await bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("1110", null, 199.65m, "Naar spaarrekening")])).IsGelukt);

        // De beginstand van een MT940-afschrift (begin 01-03) sluit aan op de beginbalans.
        Assert.True((await grootboek.Boek(wie, id, new Boekhouding.Grootboek.Journaalpost("MEM", "2026-0001", new(2026, 1, 1), "Beginbalans", [new("1100", 5000m), new("0500", -5000m)]))).IsGelukt);
        var stand = (await bank.Stand(wie, id)).Single(b => b.Dagboek == "BNK");
        Assert.Equal((5000m, 5000m, 0m), (stand.Beginsaldo, stand.BeginGrootboek, stand.Beginverschil));
    }

    [Fact]
    public async Task Een_afschrift_dat_niet_sluit_wordt_geweigerd_en_er_wordt_niets_ingelezen()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();

        var uitkomst = await bank.Lees(wie, id, Afschrift(eindsaldo: "000000005000,00"), "ing.mt940");

        Assert.False(uitkomst.IsGelukt);
        Assert.Contains("klopt niet", uitkomst.Fouten[0], StringComparison.Ordinal);
        Assert.Empty(await bank.Lijst(wie, id, ookGeboekt: true));
    }

    [Fact]
    public async Task Een_rekening_die_niet_van_de_administratie_is_wordt_geweigerd()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            (await db.Administraties.SingleAsync(a => a.Id == id)).Ibans = ["NL91ABNA0417164300"];
            await db.SaveChangesAsync();
        }

        var uitkomst = await app.Dienst<BankDienst>().Lees(wie, id, Afschrift(), "ing.mt940");

        Assert.False(uitkomst.IsGelukt);
        Assert.Contains("hoort niet bij deze administratie", uitkomst.Fouten[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_beginsaldo_dat_niet_aansluit_op_het_vorige_afschrift_geeft_een_melding()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        await bank.Lees(wie, id, Afschrift(), "maart.mt940");

        var april = await bank.Lees(wie, id, Afschrift(april: true), "april.mt940");

        Assert.True(april.IsGelukt, string.Join("; ", april.Fouten));
        Assert.Equal(3, april.Waarde!.Nieuw);
        Assert.Contains("sluit niet aan", Assert.Single(april.Waarde.Meldingen), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_pinbetaling_wordt_op_bedrag_datum_en_winkelnaam_vanzelf_afgeletterd_op_de_bon()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();

        // Een bon van de bouwmarkt van 14 maart (€ 24,99), geboekt op een leverancier zonder IBAN.
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet("0048213", "2026-03-14")), "bon.xml", null);
        Assert.True((await inkoop.Boek(wie, id, gelezen.DocumentId!.Value, new Factuurinvoer(null, new NieuweRelatie("Bouwmarkt De Hamer", null, null, null), "0048213",
            new(2026, 3, 14), new(2026, 3, 14), "Schroeven", [new Boekhouding.Facturen.Factuurregel("Schroeven", "4310", "I21", 20.65m, 4.34m)]))).IsGelukt);

        // Het afschrift: de pinbetaling twee dagen later geboekt, met de dag en de winkel in de omschrijving; en later
        // in de maand nog een keer hetzelfde bedrag bij dezelfde winkel, zonder bon.
        const string Mt940 = """
            :20:P260331000000001
            :25:NL20INGB0001234567EUR
            :28C:00000
            :60F:C260301EUR000000005000,00
            :61:2603160316D000000000024,99NBEANONREF
            :86:BEA, Betaalpas BOUWMARKT DE HAMER,PAS012
            NR:4SF001, 14.03.26/16.42 AMERSFOORT
            :61:2603300330D000000000024,99NBEANONREF
            :86:BEA, Betaalpas BOUWMARKT DE HAMER,PAS012
            NR:4SF001, 30.03.26/09.15 AMERSFOORT
            :62F:C260331EUR000000004950,02
            -
            """;

        var bank = await app.Dienst<BankDienst>().Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(Mt940)), "pin.mt940");

        Assert.True(bank.IsGelukt, string.Join("; ", bank.Fouten));
        Assert.Equal((2, 1), (bank.Waarde!.Nieuw, bank.Waarde.Automatisch));
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        Assert.Equal(0m, (await db.OpenstaandePosten.SingleAsync()).Openstaand);
        var mutaties = await db.Banktransacties.OrderBy(t => t.Datum).ToListAsync();
        Assert.Equal([Banktransactiestatus.Geboekt, Banktransactiestatus.TeVerwerken], mutaties.Select(t => t.Status));
        Assert.StartsWith("Afgeletterd", mutaties[0].Melding, StringComparison.Ordinal);
        Assert.Contains("pinbetaling", mutaties[0].Melding, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Factuurnummer_en_bedrag_gelijk_wordt_automatisch_afgeletterd()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await BoekBelnet(wie, id);

        var gelezen = await app.Dienst<BankDienst>().Lees(wie, id, Afschrift(belnet: "24,99"), "ing.mt940");

        Assert.Equal(1, gelezen.Waarde!.Automatisch);
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        Assert.Equal(0m, (await db.OpenstaandePosten.SingleAsync()).Openstaand);
        var belnet = await db.Banktransacties.SingleAsync(t => t.Bedrag == -24.99m);
        Assert.Equal(Banktransactiestatus.Geboekt, belnet.Status);
        Assert.StartsWith("Afgeletterd", belnet.Melding, StringComparison.Ordinal);
        Assert.Equal(Verwerkingswijze.Afgeletterd, belnet.Verwerking);
        var proef = await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026);
        Assert.Equal((0m, -24.99m), (Saldo(proef, "1600"), Saldo(proef, "1100")));
        Assert.Empty(await app.Dienst<GrootboekDienst>().ControleerKeten(wie, id));
    }

    [Fact]
    public async Task De_openstaande_posten_bij_het_afletteren_hebben_de_omschrijving_van_de_factuur()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await BoekBelnet(wie, id, metIban: false);
        var bank = app.Dienst<BankDienst>();
        await bank.Lees(wie, id, Afschrift(), "ing.mt940");
        var mutatie = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -25m);

        var verwerking = (await bank.Verwerking(wie, id, mutatie.Id))!;
        var post = Assert.Single(verwerking.OpenPosten);
        var omschrijving = verwerking.Omschrijving(post.Id);
        Assert.Contains("Abonnement", omschrijving);
        Assert.Equal("", verwerking.Omschrijving(Guid.NewGuid()));
        Assert.Equal(omschrijving, (await bank.OpenPosten(wie, id)).Single().Omschrijving);
    }

    [Fact]
    public async Task Voorstel_bevestigen_lettert_af_en_leert_het_iban_bij_de_relatie()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await BoekBelnet(wie, id, metIban: false);
        var bank = app.Dienst<BankDienst>();
        await bank.Lees(wie, id, Afschrift(), "ing.mt940");
        var mutatie = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -25m);

        var verwerking = (await bank.Verwerking(wie, id, mutatie.Id))!;
        var kandidaat = verwerking.Voorstel.Afletteren.Kandidaten[0];
        Assert.Equal(("Factuurnummer, ander bedrag", Boekhouding.Afletteren.Zekerheid.Voorstel), (kandidaat.Reden, kandidaat.Zekerheid));
        Assert.Single(verwerking.OpenPosten);

        var uitkomst = await bank.Afletteren(wie, id, mutatie.Id, [.. kandidaat.Posten.Select(p => p.Id)]);

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        // Een cent te veel betaald: te vorderen op de factuur, niet naar de vraagposten.
        Assert.Equal(0.01m, (await db.OpenstaandePosten.SingleAsync()).Openstaand);
        Assert.Equal(["NL63TRIO0212345678"], (await db.Relaties.SingleAsync()).Ibans);
        var proef = await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026);
        Assert.Equal((0.01m, 0m), (Saldo(proef, "1600"), Saldo(proef, "2000")));
        Assert.False((await bank.Afletteren(wie, id, mutatie.Id, [kandidaat.Posten[0].Id])).IsGelukt);
    }

    [Fact]
    public async Task Op_rekening_met_btw_en_een_automatische_regel_bij_het_volgende_afschrift()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        await bank.Lees(wie, id, Afschrift(), "maart.mt940");
        var jansen = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -199.65m);

        Assert.False((await bank.OpRekening(wie, id, jansen.Id, "1600", null, null)).IsGelukt);
        var uitkomst = await bank.OpRekening(wie, id, jansen.Id, "4300", "I21", "Kantoorartikelen");

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        Assert.Equal(Verwerkingswijze.Handmatig, (await bank.Lijst(wie, id, ookGeboekt: true)).Single(m => m.Id == jansen.Id).Verwerking);
        var proef = await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026);
        Assert.Equal((165m, 34.65m, -199.65m), (Saldo(proef, "4300"), Saldo(proef, "1500"), Saldo(proef, "1100")));
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen))
        {
            var keuze = await db.Leerkeuzes.SingleAsync();
            Assert.Equal(("B|iban|NL36INGB0007654321", "4300", "I21", -199.65m), (keuze.Sleutel, keuze.Rekeningnummer, keuze.BtwCode, keuze.Bedrag));
        }

        // Aanpassen: de kostenrekening mag anders, de bankregel en de datum niet; de mutatie wijst naar de nieuwe boeking.
        var grootboek = app.Dienst<GrootboekDienst>();
        var boeking = (await grootboek.Posten(wie, id, "BNK")).Single().Post;
        var anders = boeking with { Regels = [.. boeking.Regels.Select(r => r.Rekeningnummer == "4300" ? r with { Rekeningnummer = "4320" } : r)] };
        var bankAnders = anders with { Regels = [.. anders.Regels.Select(r => r.Rekeningnummer == "1100" ? r with { Bedrag = -199m } : r.Rekeningnummer == "4320" ? r with { Bedrag = r.Bedrag - 0.65m } : r)] };
        Assert.Equal(["De regels op 1100 horen bij het bankafschrift of de openstaande posten en kunnen niet veranderen."], (await grootboek.PasAan(wie, id, "BNK", boeking.Boekstuk, bankAnders)).Fouten);
        var aangepast = await grootboek.PasAan(wie, id, "BNK", boeking.Boekstuk, anders);
        Assert.True(aangepast.IsGelukt, string.Join("; ", aangepast.Fouten));
        Assert.Equal((0m, 165m, -199.65m), (Saldo(await grootboek.Proefbalans(wie, id, 2026), "4300"), Saldo(await grootboek.Proefbalans(wie, id, 2026), "4320"), Saldo(await grootboek.Proefbalans(wie, id, 2026), "1100")));
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen))
        {
            var nieuweBoeking = await db.Geldend.SingleAsync(b => b.Dagboek == "BNK" && b.Boekstuk == boeking.Boekstuk);
            Assert.Equal((2, nieuweBoeking.Id), (nieuweBoeking.Versie, (await db.Banktransacties.SingleAsync(t => t.Id == jansen.Id)).BoekingId));
        }

        var regel = await app.Dienst<InrichtingDienst>().VoegRegelToe(wie, id,
            new Verwerkingsregel("Jansen", "4300", "I21", Automatisch: true, Soort: Verwerkingssoort.Bankmutatie, TegenIban: "NL36INGB0007654321", Omschrijving: "Onderhoud #maand #jaar"));
        Assert.True(regel.IsGelukt, string.Join("; ", regel.Fouten));
        var april = await bank.Lees(wie, id, Afschrift(april: true), "april.mt940");

        Assert.Equal(1, april.Waarde!.Automatisch);
        var lijst = await bank.Lijst(wie, id, ookGeboekt: true);
        Assert.Equal(Verwerkingswijze.Autocodering, lijst.Single(m => m.Bedrag == -199.65m && m.Datum.Month == 4).Verwerking);
        Assert.All(lijst.Where(m => m.Status == Banktransactiestatus.TeVerwerken), m => Assert.Equal(Verwerkingswijze.Onbekend, m.Verwerking));
        Assert.Equal(165m, Saldo(await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026), "4300"));
        // De vaste omschrijving van de regel, met de maand en het jaar van de mutatie.
        var kaart = await app.Dienst<GrootboekDienst>().Kaart(wie, id, "4300", new(2026, 4, 1), new(2026, 4, 30));
        Assert.Contains(kaart.Mutaties, m => m.Omschrijving == "Onderhoud april 2026");
    }

    [Fact]
    public async Task Factuur_geupload_bij_een_betaling_wordt_na_het_boeken_gekoppeld()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        var inkoop = app.Dienst<InkoopDienst>();
        await bank.Lees(wie, id, Afschrift(belnet: "24,99"), "ing.mt940");
        var betaling = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -24.99m);

        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet("BN-2026-0311", "2026-03-01")), "belnet.xml", null, betaling.Id);
        var uitkomst = await inkoop.Boek(wie, id, gelezen.DocumentId!.Value, new Factuurinvoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "BN-2026-0311",
            new(2026, 3, 1), new(2026, 3, 15), "Abonnement", [new Boekhouding.Facturen.Factuurregel("Abonnement", "4310", "I21", 20.65m, 4.34m)]));

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        Assert.DoesNotContain(await bank.Lijst(wie, id), m => m.Id == betaling.Id);
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        Assert.Equal(0m, (await db.OpenstaandePosten.SingleAsync()).Openstaand);
        Assert.Equal(["NL63TRIO0212345678"], (await db.Relaties.SingleAsync()).Ibans);
        Assert.StartsWith("Gekoppeld", (await db.Banktransacties.SingleAsync(t => t.Id == betaling.Id)).Melding, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_factuur_die_later_binnenkomt_lettert_de_betaling_alsnog_af()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        await bank.Lees(wie, id, Afschrift(belnet: "24,99"), "ing.mt940");
        Assert.Equal(3, (await bank.Lijst(wie, id)).Count);

        await BoekBelnet(wie, id);

        Assert.Equal(2, (await bank.Lijst(wie, id)).Count);
        Assert.Empty(await bank.OpenPosten(wie, id));
    }

    [Fact]
    public async Task Een_deelbetaling_met_factuurnummer_en_iban_lettert_automatisch_af()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        await BoekBelnet(wie, id);
        var open = (await bank.OpenPosten(wie, id)).Single();
        Assert.Equal(("Belnet B.V.", -24.99m, false), (open.Naam, open.Openstaand, open.Deels));

        Assert.Equal(1, (await bank.Lees(wie, id, Afschrift(belnet: "20,00"), "ing.mt940")).Waarde!.Automatisch);

        Assert.DoesNotContain(await bank.Lijst(wie, id), m => m.Bedrag == -20m);
        var post = (await bank.OpenPosten(wie, id)).Single();
        Assert.Equal((-4.99m, true, new DateOnly(2026, 3, 15)), (post.Openstaand, post.Deels, post.Vervaldatum));
        Assert.Equal(("2000", 0m), await bank.Vraagposten(wie, id));
        var buiten = await app.Gebruiker("Buiten");
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.OpenPosten(buiten, id));
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.Vraagposten(buiten, id));
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.NaFactuur(buiten, id, post.Id, null));
    }

    [Fact]
    public async Task Openstaande_posten_crediteuren_op_een_peildatum_met_pdf_opmaak()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Voorbeeld Crediteuren B.V.");
        var bank = app.Dienst<BankDienst>();
        await BoekBelnet(wie, id);
        await bank.Lees(wie, id, Afschrift(belnet: "20,00"), "ing.mt940");
        var openposten = app.Dienst<OpenpostenDienst>();

        var voor = await openposten.Crediteuren(wie, id, new(2026, 3, 1));
        var na = await openposten.Crediteuren(wie, id, new(2026, 3, 31));

        var post = Assert.Single(Assert.Single(voor.Relaties).Posten);
        Assert.Equal(("Belnet B.V.", "BN-2026-0311", 24.99m, 0m, 24.99m, 0), (voor.Relaties[0].Naam, post.Factuurnummer, post.Factuurbedrag, post.Betaald, post.Openstaand, post.Ouderdom));
        Assert.Equal(("INK", true), (post.Dagboek, post.Document is not null));
        var later = Assert.Single(Assert.Single(na.Relaties).Posten);
        Assert.Equal((20m, 4.99m, 30), (later.Betaald, later.Openstaand, later.Ouderdom));
        Assert.Equal((24.99m, 20m, 4.99m), (na.Factuurbedrag, na.Betaald, na.Openstaand));
        Assert.Empty((await openposten.Crediteuren(wie, id, new(2026, 2, 28))).Relaties);
        Assert.Empty((await openposten.Crediteuren(wie, id, new(2026, 3, 31), "ANDERE")).Relaties);

        var html = Export.OpenpostenHtml.Maak(na);
        Assert.Contains("Voorbeeld Crediteuren B.V.", html, StringComparison.Ordinal);
        Assert.Contains("31-03-2026", html, StringComparison.Ordinal);
        Assert.Contains("Totaal generaal", html, StringComparison.Ordinal);
        Assert.Contains("4,99", html, StringComparison.Ordinal);
        var buiten = await app.Gebruiker("Buiten Crediteuren");
        await Assert.ThrowsAsync<GeenToegangException>(() => openposten.Crediteuren(buiten, id, new(2026, 3, 31)));
    }

    [Fact]
    public async Task Te_veel_betaald_via_de_bank_blijft_als_te_vorderen_op_de_factuur()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Overbetaling B.V.");
        var bank = app.Dienst<BankDienst>();
        await BoekBelnet(wie, id);
        await bank.Lees(wie, id, Afschrift(belnet: "30,00"), "ing.mt940");
        var mutatie = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -30m);

        Assert.True((await bank.Afletteren(wie, id, mutatie.Id, [(await bank.OpenPosten(wie, id)).Single().Id])).IsGelukt);

        var post = Assert.Single(Assert.Single((await app.Dienst<OpenpostenDienst>().Crediteuren(wie, id, new(2026, 3, 31))).Relaties).Posten);
        Assert.Equal((24.99m, 30m, -5.01m), (post.Factuurbedrag, post.Betaald, post.Openstaand));
        Assert.Equal(5.01m, (await bank.OpenPosten(wie, id)).Single().Openstaand);
        Assert.Equal(("2000", 0m), await bank.Vraagposten(wie, id));
        Assert.Equal(24.99m, (await app.Dienst<OpenpostenDienst>().Crediteuren(wie, id, new(2026, 3, 1))).Openstaand);
    }

    [Fact]
    public async Task Een_klein_betaalverschil_wordt_automatisch_afgeboekt_als_de_administratie_dat_wil()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Betaalverschil B.V.");
        var bank = app.Dienst<BankDienst>();
        var inrichting = app.Dienst<InrichtingDienst>();
        var huidig = await inrichting.Instellingen(wie, id);
        Assert.Contains("rekening voor kleine betaalverschillen", (await inrichting.WijzigInstellingen(wie, id, huidig with { Afwijkend = huidig.Afwijkend with { Betaalverschil = 1m } })).Fouten[0], StringComparison.Ordinal);
        Assert.True((await inrichting.WijzigInstellingen(wie, id, huidig with { Afwijkend = huidig.Afwijkend with { Betaalverschil = 1m, Verschilrekening = "9000" } })).IsGelukt);
        await BoekBelnet(wie, id);

        var gelezen = await bank.Lees(wie, id, Afschrift(belnet: "25,00"), "ing.mt940");

        Assert.Equal(1, gelezen.Waarde!.Automatisch);
        Assert.Empty(await bank.OpenPosten(wie, id));
        var proef = await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026);
        Assert.Equal((0.01m, 0m), (Saldo(proef, "9000"), Saldo(proef, "1600")));
        Assert.Empty(await app.Dienst<GrootboekDienst>().ControleerKeten(wie, id));

        // 25,00 betaald op een inkoopfactuur van 24,99: een cent te veel (niet te weinig).
        var melding = (await bank.Lijst(wie, id, ookGeboekt: true)).Single(m => m.Bedrag == -25m).Melding;
        Assert.Contains("€ 0,01 te veel betaald", melding, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_bewaard_concept_verdwijnt_als_de_mutatie_geboekt_of_verwijderd_wordt()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Concept Bank B.V.");
        var bank = app.Dienst<BankDienst>();
        var concepten = app.Dienst<ConceptDienst>();
        await bank.Lees(wie, id, Afschrift(), "ing.mt940");
        var lijst = await bank.Lijst(wie, id);
        var (eerste, tweede, derde) = (lijst[0].Id, lijst[1].Id, lijst[2].Id);
        foreach (var m in new[] { eerste, tweede, derde })
        {
            await concepten.Bewaar(wie, id, Conceptsoort.Bank, m, new List<string>(), "Concept");
        }

        Assert.True((await bank.OpRekening(wie, id, eerste, "4300", null, null)).IsGelukt);
        Assert.True((await bank.OpRekening(wie, id, [tweede], "4300", null)).IsGelukt);
        Assert.True((await bank.Verwijder(wie, id, [derde])).IsGelukt);

        Assert.Empty(await concepten.Met(wie, id, Conceptsoort.Bank));
    }

    [Fact]
    public async Task Een_groter_verschil_dan_de_grens_blijft_een_deelbetaling()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Grens Betaalverschil B.V.");
        var bank = app.Dienst<BankDienst>();
        var inrichting = app.Dienst<InrichtingDienst>();
        var huidig = await inrichting.Instellingen(wie, id);
        Assert.True((await inrichting.WijzigInstellingen(wie, id, huidig with { Afwijkend = huidig.Afwijkend with { Betaalverschil = 1m, Verschilrekening = "9000" } })).IsGelukt);
        await BoekBelnet(wie, id);

        await bank.Lees(wie, id, Afschrift(belnet: "20,00"), "ing.mt940");

        Assert.Equal(-4.99m, (await bank.OpenPosten(wie, id)).Single().Openstaand);
        Assert.Equal(0m, Saldo(await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026), "9000"));
    }

    [Fact]
    public async Task Aansluitingen_van_bank_crediteuren_en_vraagposten()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Aansluiting B.V.");
        var bank = app.Dienst<BankDienst>();
        var dienst = app.Dienst<AansluitingDienst>();
        await BoekBelnet(wie, id);
        Assert.Contains(await dienst.Aansluitingen(wie, id), a => a.Soort == Aansluitingsoort.Bank && a.Bron is null);

        await bank.Lees(wie, id, Afschrift(belnet: "20,00"), "ing.mt940");
        var lijst = await dienst.Aansluitingen(wie, id);

        var bankstand = Assert.Single(await bank.Stand(wie, id));
        Assert.Equal((new DateOnly(2026, 3, 31), 5990.35m, 2), (bankstand.Tot, bankstand.Saldo, bankstand.TeVerwerken));
        var rekening = lijst.Single(a => a.Soort == Aansluitingsoort.Bank);
        Assert.Equal(5990.35m, rekening.Bron);
        Assert.False(rekening.Sluit);
        Assert.Contains("2 mutaties te verwerken", rekening.Toelichting, StringComparison.Ordinal);
        var crediteuren = lijst.Single(a => a.Soort == Aansluitingsoort.Crediteuren);
        Assert.Equal((-4.99m, -4.99m, true), (crediteuren.Grootboek, crediteuren.Bron, crediteuren.Sluit));
        Assert.True(lijst.Single(a => a.Soort == Aansluitingsoort.Vraagposten).Sluit);
        foreach (var m in await bank.Lijst(wie, id))
        {
            Assert.True((await bank.OpRekening(wie, id, m.Id, "9000", null, null)).IsGelukt);
        }

        Assert.False((await dienst.Aansluitingen(wie, id)).Single(a => a.Soort == Aansluitingsoort.Bank).Sluit);
        var beginbalans = new Boekhouding.Grootboek.Journaalpost("MEM", "2026-0001", new(2026, 1, 1), "Beginbalans", [new Boekhouding.Grootboek.Journaalregel("1100", 5000m), new Boekhouding.Grootboek.Journaalregel("0500", -5000m)]);
        Assert.True((await app.Dienst<GrootboekDienst>().Boek(wie, id, beginbalans)).IsGelukt);

        Assert.True((await dienst.Aansluitingen(wie, id)).Single(a => a.Soort == Aansluitingsoort.Bank).Sluit);
        var buiten = await app.Gebruiker("Buiten Aansluiting");
        await Assert.ThrowsAsync<GeenToegangException>(() => dienst.Aansluitingen(buiten, id));
    }

    [Fact]
    public async Task Een_mutatie_verdelen_over_regels_met_btw_en_een_openstaande_post()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Verdelen B.V.");
        var bank = app.Dienst<BankDienst>();
        await BoekBelnet(wie, id);
        await bank.Lees(wie, id, Afschrift(belnet: "30,00"), "ing.mt940");
        var lijst = await bank.Lijst(wie, id);
        var jansen = lijst.Single(m => m.Bedrag == -199.65m);
        var belnet = lijst.Single(m => m.Bedrag == -30m);

        Assert.Contains("sluiten niet", (await bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("4300", "I21", 150m)])).Fouten[0], StringComparison.Ordinal);
        Assert.Contains("openstaande post", (await bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("1600", null, 199.65m)])).Fouten[0], StringComparison.Ordinal);
        // Te veel op een regel en het verschil met een min op een volgende regel (zoals "Nog een regel" voorstelt).
        Assert.Contains("sluiten niet", (await bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("4300", "I21", 150m), new Bankregelinvoer("4330", null, 60m), new Bankregelinvoer("4330", null, 10.35m)])).Fouten[0], StringComparison.Ordinal);
        // Het btw-bedrag met de hand: alleen bij een code met btw, en niet hoger dan de regel.
        Assert.Contains("kies een btw-code met btw", (await bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("4300", null, 199.65m, Btw: 10m)])).Fouten[0], StringComparison.Ordinal);
        Assert.Contains("hoger dan de regel", (await bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("4300", "I21", 199.65m, Btw: 200m)])).Fouten[0], StringComparison.Ordinal);
        // Op de bon stond 26,00 btw in plaats van de 26,03 die uit 21% volgt.
        var verdeeld = await bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("4300", "I21", 150m, "Papier", Btw: 26m), new Bankregelinvoer("4330", null, 60m, "Contributie"), new Bankregelinvoer("4330", null, -10.35m, "Korting contributie")]);
        Assert.True(verdeeld.IsGelukt, string.Join("; ", verdeeld.Fouten));

        var post = (await bank.OpenPosten(wie, id)).Single();
        var metPost = await bank.Verdeel(wie, id, belnet.Id, [post.Id], [new Bankregelinvoer("9000", null, 5.01m, "Verschil")]);
        Assert.True(metPost.IsGelukt, string.Join("; ", metPost.Fouten));

        Assert.Empty(await bank.OpenPosten(wie, id));
        Assert.DoesNotContain(await bank.Lijst(wie, id), m => m.Id == jansen.Id || m.Id == belnet.Id);
        var proef = await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026);
        Assert.Equal((124m, 49.65m, 5.01m, 0m), (Saldo(proef, "4300"), Saldo(proef, "4330"), Saldo(proef, "9000"), Saldo(proef, "1600")));
        Assert.Equal(4.34m + 26m, Saldo(proef, "1500"));
        Assert.Empty(await app.Dienst<GrootboekDienst>().ControleerKeten(wie, id));
        var buiten = await app.Gebruiker("Buiten Verdelen");
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.Verdeel(buiten, id, jansen.Id, [], []));
    }

    [Fact]
    public async Task Twee_keer_tegelijk_boeken_geeft_een_boeking()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return; // SQLite: één schrijver tegelijk (de Windows-app), geen gelijktijdige transacties.
        }

        var wie = await app.Beheerder();
        var id = await app.Administratie("Dubbelklik B.V.");
        var bank = app.Dienst<BankDienst>();
        await bank.Lees(wie, id, Afschrift(), "ing.mt940");
        var jansen = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -199.65m);

        // Twee keer op Boeken voordat de eerste klaar is (dubbelklik, of twee schermen tegelijk).
        var uitkomsten = await Task.WhenAll(
            bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("4300", "I21", 199.65m, "Papier")]),
            bank.Verdeel(wie, id, jansen.Id, [], [new Bankregelinvoer("4300", "I21", 199.65m, "Papier")]));

        Assert.Equal(1, uitkomsten.Count(u => u.IsGelukt));
        Assert.Single(await app.Dienst<GrootboekDienst>().Posten(wie, id, "BNK"));
        Assert.Equal(-199.65m, Saldo(await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026), "1100"));
    }

    [Fact]
    public async Task Een_regel_op_een_openstaande_post_met_een_deel_van_het_bedrag()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Deel Post B.V.");
        var bank = app.Dienst<BankDienst>();
        await BoekBelnet(wie, id);
        await bank.Lees(wie, id, Afschrift(belnet: "30,00"), "ing.mt940");
        var belnet = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -30m);
        var post = (await bank.OpenPosten(wie, id)).Single();

        Assert.Equal(["Een openstaande post staat er twee keer in."],
            (await bank.Verdeel(wie, id, belnet.Id, [post.Id], [new Bankregelinvoer("", null, 20m, Post: post.Id), new Bankregelinvoer("9000", null, 10m)])).Fouten);
        var uitkomst = await bank.Verdeel(wie, id, belnet.Id, [], [new Bankregelinvoer("", null, 20m, Post: post.Id), new Bankregelinvoer("9000", null, 10m, "Kosten")]);

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        Assert.Equal(-4.99m, (await bank.OpenPosten(wie, id)).Single().Openstaand);
        var proef = await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026);
        Assert.Equal((-4.99m, 10m), (Saldo(proef, "1600"), Saldo(proef, "9000")));
    }

    [Fact]
    public async Task Opnieuw_afletteren_boekt_wat_na_het_inlezen_zeker_is_geworden()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        await bank.Lees(wie, id, Afschrift(), "ing.mt940");
        Assert.True((await app.Dienst<InrichtingDienst>().VoegRegelToe(wie, id,
            new Verwerkingsregel("Jansen", "4300", "I21", Automatisch: true, Soort: Verwerkingssoort.Bankmutatie, TegenIban: "NL36INGB0007654321"))).IsGelukt);

        var opnieuw = await bank.VerwerkOpnieuw(wie, id);

        Assert.Equal(new Herverwerking(3, 1), opnieuw);
        Assert.DoesNotContain(await bank.Lijst(wie, id), m => m.Bedrag == -199.65m);
        Assert.Equal(new Herverwerking(2, 0), await bank.VerwerkOpnieuw(wie, id));
        var inzien = await app.Gebruiker("Inzien");
        await app.Dienst<AdministratieDienst>().ZetLid(id, inzien.Id!.Value, Lidmaatschapsrol.Inzien, wie);
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.VerwerkOpnieuw(inzien, id));
    }

    /// <summary>
    /// Automatisch verwerken ziet in één afschrift wat de boekingen ervoor veranderden: de tweede betaling aan Belnet
    /// zonder factuurnummer is zeker omdat de eerste de andere factuur al afletterde; de tweede tankbeurt (boven de grens
    /// van de regel) gaat vanzelf omdat de eerste, via de regel, de tweede bevestiging in het leergeheugen werd; en de
    /// betaling met het nummer van een factuur van vorig jaar telt pas als dubbele betaling zolang er nog een mutatie van
    /// binnen een jaar na die factuur te verwerken is (daarna gaat hij op de regel van Belnet).
    /// </summary>
    [Fact]
    public async Task Automatisch_verwerken_ziet_wat_de_boekingen_ervoor_in_hetzelfde_afschrift_veranderden()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Reeks Automatisch B.V.");
        await app.ZetDrempel(wie, id, 2);
        var bank = app.Dienst<BankDienst>();
        const string belnet = "NL63TRIO0212345678";
        Stream Bestand(decimal begin, params Boekhouding.Bank.Bankmutatie[] mutaties)
        {
            var afschrift = new Boekhouding.Bank.Bankafschrift(EigenIban, $"{mutaties[0].Datum.Year}", "EUR", mutaties[0].Datum.AddDays(-1), begin, mutaties[^1].Datum,
                begin + mutaties.Sum(m => m.Bedrag), mutaties);
            return new MemoryStream(Encoding.Latin1.GetBytes(Boekhouding.Bank.Mt940Schrijver.Schrijf(afschrift)));
        }

        // Vorig jaar: factuur BN-2025-0601 betaald, en een tankbeurt met de hand op 4300 (de eerste bevestiging).
        await BoekBelnet(wie, id, "BN-2025-0601", "2025-06-01");
        var vorigJaar = await bank.Lees(wie, id, Bestand(1000m,
            new(new(2025, 6, 10), -24.99m, "Factuur BN-2025-0601", belnet, "Belnet B.V."),
            new(new(2025, 6, 12), -45m, "Betaalautomaat", null, "Tankstation De Pomp")), "2025.mt940");
        Assert.Equal(1, vorigJaar.Waarde!.Automatisch);
        var tank = (await bank.Lijst(wie, id)).Single();
        Assert.True((await bank.OpRekening(wie, id, tank.Id, "4300", null, null)).IsGelukt);

        await BoekBelnet(wie, id, "BN-2026-0311", "2026-03-01");
        await BoekBelnet(wie, id, "BN-2026-0312", "2026-03-02");
        var inrichting = app.Dienst<InrichtingDienst>();
        Assert.True((await inrichting.VoegRegelToe(wie, id, new Verwerkingsregel("Tanken", "4300", null, Automatisch: true, Soort: Verwerkingssoort.Bankmutatie,
            NaamBevat: "Tankstation De Pomp", BedragTot: 50m))).IsGelukt);
        Assert.True((await inrichting.VoegRegelToe(wie, id, new Verwerkingsregel("Belnet", "4310", null, Automatisch: true, Soort: Verwerkingssoort.Bankmutatie, TegenIban: belnet))).IsGelukt);

        var gelezen = await bank.Lees(wie, id, Bestand(930.01m,
            new(new(2026, 3, 20), -24.99m, "Factuur BN-2026-0311", belnet, "Belnet B.V."),
            new(new(2026, 3, 21), -24.99m, "Abonnement", belnet, "Belnet B.V."),
            new(new(2026, 4, 2), -40m, "Betaalautomaat", null, "Tankstation De Pomp"),
            new(new(2026, 4, 9), -55m, "Betaalautomaat", null, "Tankstation De Pomp"),
            new(new(2026, 7, 1), -24.99m, "Factuur BN-2025-0601", belnet, "Belnet B.V."),
            new(new(2026, 7, 2), -30m, "Diversen")), "2026.mt940");

        Assert.True(gelezen.IsGelukt, string.Join("; ", gelezen.Fouten));
        var lijst = (await bank.Lijst(wie, id, ookGeboekt: true)).Where(m => m.Datum.Year == 2026).OrderBy(m => m.Datum).ToList();
        Assert.Equal(
        [
            (Banktransactiestatus.Geboekt, Verwerkingswijze.Afgeletterd, "Afgeletterd: factuurnummer"),
            (Banktransactiestatus.Geboekt, Verwerkingswijze.Afgeletterd, "Afgeletterd: iban en bedrag"),
            (Banktransactiestatus.Geboekt, Verwerkingswijze.Autocodering, "Regel: Tanken"),
            (Banktransactiestatus.Geboekt, Verwerkingswijze.Autocodering, "Geleerd: 2 keer op rij dezelfde keuze"),
            (Banktransactiestatus.Geboekt, Verwerkingswijze.Autocodering, "Regel: Belnet"),
            (Banktransactiestatus.TeVerwerken, Verwerkingswijze.Onbekend, "Geen factuur of regel gevonden"),
        ], lijst.Select(m => (m.Status, m.Verwerking, m.Melding)).ToList());
        Assert.Equal(5, gelezen.Waarde!.Automatisch);
        Assert.Empty(await bank.OpenPosten(wie, id));
        var proef = await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026);
        Assert.Equal((95m, 2 * 20.65m + 24.99m), (Saldo(proef, "4300"), Saldo(proef, "4310")));
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        Assert.Equal([-45m, -40m, -55m], await db.Leerkeuzes.Where(k => k.Rekeningnummer == "4300").OrderBy(k => k.Id).Select(k => k.Bedrag!.Value).ToListAsync());
    }

    [Fact]
    public async Task Een_regel_die_bijna_past_staat_bij_de_mutatie_en_na_aanpassen_boekt_hij()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        var inrichting = app.Dienst<InrichtingDienst>();
        await bank.Lees(wie, id, Afschrift(), "ing.mt940");
        var regel = new Verwerkingsregel("Jansen", "4300", "I21", Automatisch: true, Soort: Verwerkingssoort.Bankmutatie,
            TegenIban: "NL36INGB0007654321", BedragTot: 100m);
        Assert.True((await inrichting.VoegRegelToe(wie, id, regel)).IsGelukt);
        Assert.Equal(0, (await bank.VerwerkOpnieuw(wie, id)).Geboekt);
        var mutatie = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -199.65m);

        var treffer = (await bank.Verwerking(wie, id, mutatie.Id))!.Regel;

        Assert.NotNull(treffer);
        Assert.Equal(("Jansen", false), (treffer.Regel.Naam, treffer.Past));
        Assert.True((await inrichting.WijzigRegel(wie, id, treffer.Id, treffer.Regel with { BedragTot = 200m })).IsGelukt);
        Assert.Equal(1, (await bank.VerwerkOpnieuw(wie, id)).Geboekt);
        Assert.DoesNotContain(await bank.Lijst(wie, id), m => m.Bedrag == -199.65m);
    }

    [Fact]
    public async Task Een_betaling_aan_de_belastingdienst_krijgt_de_rekening_van_die_belasting_als_voorstel()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Schema OVPA B.V.", schema: Boekhouding.Grootboek.Schemakeuze.Ovpa);
        var bank = app.Dienst<BankDienst>();
        // De naam staat over twee regels ("Kantoor" en "handel Jansen"): de lezer plakt ze aan elkaar.
        var tekst = new StreamReader(Afschrift()).ReadToEnd()
            .Replace("CNTP/NL36INGB0007654321/INGBNL2A/Kantoor", "CNTP/NL86INGB0002445588/INGBNL2A/Belasting", StringComparison.Ordinal)
            .Replace("handel Jansen/ZWOLLE////REMI/USTD//Betaling inkoop/", "dienst/APELDOORN////REMI/USTD//8123.45.678.B.01/", StringComparison.Ordinal);
        Assert.Contains("NL86INGB0002445588", tekst, StringComparison.Ordinal);
        await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(tekst)), "ing.mt940");
        var betaling = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -199.65m);

        var advies = (await bank.Verwerking(wie, id, betaling.Id))!.Voorstel.Advies;

        Assert.Equal(("1820", null, false, "Belastingdienst: omzetbelasting"), (advies.Rekeningnummer, advies.BtwCode, advies.Automatisch, advies.Reden));
        Assert.Equal("1010", (await app.Dienst<GrootboekDienst>().Dagboeken(wie, id)).Single(d => d.Soort == Boekhouding.Grootboek.Dagboeksoort.Bank).Rekeningnummer);
        Assert.Equal("I21", (await app.Dienst<GrootboekDienst>().Schema(wie, id)).Zoek("4100")!.BtwCode);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.AdministratieAangemaakt && r.Details == "BV; rekeningschema Standaard schema OVPA");
    }

    [Fact]
    public async Task Wat_bij_de_btw_geleerd_is_boekt_de_loonheffing_niet_op_de_btw_rekening()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Belasting Leren B.V.", schema: Boekhouding.Grootboek.Schemakeuze.Ovpa);
        var bank = app.Dienst<BankDienst>();
        // Twee betalingen aan de Belastingdienst (hetzelfde IBAN): eerst omzetbelasting, dan loonheffingen.
        var tekst = new StreamReader(Afschrift()).ReadToEnd()
            .Replace("CNTP/NL63TRIO0212345678/TRIONL2U/Belnet B.V./UTRECHT////REMI/USTD", "CNTP/NL86INGB0002445588/INGBNL2A/Belastingdienst/APELDOORN////REMI/USTD", StringComparison.Ordinal)
            .Replace("//Factuur BN-2026-0311 maand maart/", "//8123.45.678.B.01/", StringComparison.Ordinal)
            .Replace("CNTP/NL36INGB0007654321/INGBNL2A/Kantoor", "CNTP/NL86INGB0002445588/INGBNL2A/Belasting", StringComparison.Ordinal)
            .Replace("handel Jansen/ZWOLLE////REMI/USTD//Betaling inkoop/", "dienst/APELDOORN////REMI/USTD//8123.45.678.L.01/", StringComparison.Ordinal);
        await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(tekst)), "ing.mt940");
        var lijst = await bank.Lijst(wie, id);
        var btw = lijst.Single(m => m.Bedrag == -25m);
        var loon = lijst.Single(m => m.Bedrag == -199.65m);

        // De btw-betaling op 1820 boeken: het leergeheugen onthoudt die keuze bij het IBAN van de Belastingdienst.
        Assert.Equal("1820", (await bank.Verwerking(wie, id, btw.Id))!.Voorstel.Advies.Rekeningnummer);
        Assert.True((await bank.OpRekening(wie, id, [btw.Id], "1820", null)).IsGelukt);

        // De loonheffing krijgt toch de rekening van de loonheffingen, niet de geleerde btw-rekening.
        var advies = (await bank.Verwerking(wie, id, loon.Id))!.Voorstel.Advies;
        Assert.NotEqual("1820", advies.Rekeningnummer);
        Assert.Equal(Boekhouding.Regels.Adviesbron.Herkend, advies.Bron);
        Assert.StartsWith("Belastingdienst: loonheffingen", advies.Reden, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wat_bij_de_Belastingdienst_geleerd_is_boekt_een_onbekende_belasting_niet_zelf()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Belasting Onbekend B.V.", schema: Boekhouding.Grootboek.Schemakeuze.Ovpa);
        await app.ZetDrempel(wie, id, 2);
        var bank = app.Dienst<BankDienst>();
        string NaarBelastingdienst(bool april) => new StreamReader(Afschrift(april: april)).ReadToEnd()
            .Replace("CNTP/NL63TRIO0212345678/TRIONL2U/Belnet B.V./UTRECHT////REMI/USTD", "CNTP/NL86INGB0002445588/INGBNL2A/Belastingdienst/APELDOORN////REMI/USTD", StringComparison.Ordinal)
            .Replace("//Factuur BN-2026-0311 maand maart/", "//8123.45.678.B.01/", StringComparison.Ordinal)
            .Replace("CNTP/NL36INGB0007654321/INGBNL2A/Kantoor", "CNTP/NL86INGB0002445588/INGBNL2A/Belasting", StringComparison.Ordinal)
            .Replace("handel Jansen/ZWOLLE", "dienst/APELDOORN", StringComparison.Ordinal);
        // In april hetzelfde bedrag als de btw, maar zonder kenmerk: de soort is niet te zien.
        var april = NaarBelastingdienst(april: true).Replace("D000000000199,65", "D000000000025,00", StringComparison.Ordinal)
            .Replace(":62F:C260430EUR000000006985,35", ":62F:C260430EUR000000007160,00", StringComparison.Ordinal);

        // Twee keer de btw op 1820: het leergeheugen boekt die keuze bij het IBAN van de Belastingdienst voortaan zelf.
        await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(NaarBelastingdienst(april: false))), "maart.mt940");
        await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(april)), "april.mt940");
        foreach (var btw in (await bank.Lijst(wie, id)).Where(m => m.Omschrijving.Contains("B.01", StringComparison.Ordinal)))
        {
            Assert.True((await bank.OpRekening(wie, id, [btw.Id], "1820", null)).IsGelukt);
        }

        // Een betaling zonder kenmerk of woord waaraan de belasting te zien is: het geleerde alleen als voorstel.
        var onbekend = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -25m);
        var advies = (await bank.Verwerking(wie, id, onbekend.Id))!.Voorstel;
        Assert.Equal(("1820", Boekhouding.Regels.Adviesbron.Geleerd, Boekhouding.Bank.Bankactie.Geen), (advies.Advies.Rekeningnummer, advies.Advies.Bron, advies.Automatisch));
        Assert.Equal(0, (await bank.VerwerkOpnieuw(wie, id)).Geboekt);
    }

    [Fact]
    public async Task De_beginstand_van_een_afschrift_vanaf_31_december_telt_de_beginbalans_mee()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        var tekst = new StreamReader(Afschrift()).ReadToEnd().Replace(":60F:C260301EUR", ":60F:C251231EUR", StringComparison.Ordinal);
        Assert.True((await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(tekst)), "ing.mt940")).IsGelukt);
        Assert.True((await app.Dienst<GrootboekDienst>().Boek(wie, id, new Boekhouding.Grootboek.Journaalpost("MEM", "2026-0001", new(2026, 1, 1), "Beginbalans",
            [new("1100", 5000m), new("0500", -5000m)]))).IsGelukt);

        var stand = (await bank.Stand(wie, id)).Single(b => b.Dagboek == "BNK");

        Assert.Equal((new DateOnly(2025, 12, 31), 5000m, 5000m, 0m), (stand.Van, stand.Beginsaldo, stand.BeginGrootboek, stand.Beginverschil));
    }

    [Fact]
    public async Task De_beginbalans_op_de_dag_van_de_eerste_mutatie_telt_mee_in_de_beginstand()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        // Het afschrift begint op 1 januari, en de eerste mutatie (Belnet) is ook op 1 januari.
        var tekst = new StreamReader(Afschrift()).ReadToEnd().Replace(":60F:C260301EUR", ":60F:C251231EUR", StringComparison.Ordinal)
            .Replace(":61:2603020302D", ":61:2601010101D", StringComparison.Ordinal);
        Assert.True((await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(tekst)), "ing.mt940")).IsGelukt);
        Assert.True((await app.Dienst<GrootboekDienst>().Boek(wie, id, new Boekhouding.Grootboek.Journaalpost("MEM", "2026-0001", new(2026, 1, 1), "Beginbalans",
            [new("1100", 5000m), new("0500", -5000m)]))).IsGelukt);
        var belnet = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -25m);
        Assert.Equal(new DateOnly(2026, 1, 1), belnet.Datum);
        Assert.True((await bank.OpRekening(wie, id, [belnet.Id], "4310", null)).IsGelukt);

        var stand = (await bank.Stand(wie, id)).Single(b => b.Dagboek == "BNK");

        // De beginbalans telt mee, de bankboeking van die dag niet.
        Assert.Equal((5000m, 5000m, 0m), (stand.Beginsaldo, stand.BeginGrootboek, stand.Beginverschil));
    }

    [Fact]
    public async Task Een_gestorneerde_incasso_zet_de_factuur_weer_open_en_de_tweede_incasso_betaalt_hem()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        await BoekBelnet(wie, id);
        static string Ntry(int dag, string richting, bool storno, string tekst) => $"""
            <Ntry><Amt Ccy="EUR">24.99</Amt><CdtDbtInd>{richting}</CdtDbtInd>{(storno ? "<RvslInd>true</RvslInd>" : "")}<Sts><Cd>BOOK</Cd></Sts><BookgDt><Dt>2026-11-{dag:00}</Dt></BookgDt><NtryDtls><TxDtls>
            <Refs><EndToEndId>INC-{dag}</EndToEndId><MndtId>M1</MndtId></Refs><RltdPties><Dbtr><Nm>Eigen Bedrijf</Nm></Dbtr><DbtrAcct><Id><IBAN>{EigenIban}</IBAN></Id></DbtrAcct>
            <Cdtr><Pty><Nm>Belnet B.V.</Nm></Pty></Cdtr><CdtrAcct><Id><IBAN>NL63TRIO0212345678</IBAN></Id></CdtrAcct></RltdPties><RmtInf><Ustrd>{tekst}</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry>
            """;
        var xml = $"""
            <?xml version="1.0" encoding="UTF-8"?><Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.08"><BkToCstmrStmt><Stmt><Id>S1</Id><ElctrncSeqNb>1</ElctrncSeqNb>
            <Acct><Id><IBAN>{EigenIban}</IBAN></Id><Ccy>EUR</Ccy></Acct>
            <Bal><Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy="EUR">100.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-11-16</Dt></Dt></Bal>
            <Bal><Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp><Amt Ccy="EUR">75.01</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-11-20</Dt></Dt></Bal>
            {Ntry(16, "DBIT", false, "Incasso klantnummer 123")}{Ntry(17, "CRDT", true, "Storno incasso klantnummer 123")}{Ntry(20, "DBIT", false, "Incasso klantnummer 123 tweede poging")}
            </Stmt></BkToCstmrStmt></Document>
            """;

        var gelezen = await bank.Lees(wie, id, new MemoryStream(Encoding.UTF8.GetBytes(xml)), "camt.xml");

        // De eerste incasso is vanzelf afgeletterd; de storno komt van Belnet (niet van de eigen rekening) en is een voorstel.
        Assert.Equal(1, gelezen.Waarde!.Automatisch);
        var storno = (await bank.Lijst(wie, id)).Single(m => m.Bedrag > 0);
        Assert.Equal(("Belnet B.V.", "NL63TRIO0212345678"), (storno.TegenNaam, storno.TegenIban));
        var kandidaat = Assert.Single((await bank.Verwerking(wie, id, storno.Id))!.Voorstel.Afletteren.Kandidaten);
        Assert.StartsWith("Storno", kandidaat.Reden, StringComparison.Ordinal);

        // Afletteren zet de factuur weer open; daarna betaalt de tweede incasso hem.
        Assert.True((await bank.Afletteren(wie, id, storno.Id, [kandidaat.Posten[0].Id])).IsGelukt);
        Assert.Equal(-24.99m, Assert.Single(await bank.OpenPosten(wie, id)).Openstaand);
        Assert.Equal(1, (await bank.VerwerkOpnieuw(wie, id)).Geboekt);
        Assert.Empty(await bank.Lijst(wie, id));
        Assert.Empty(await bank.OpenPosten(wie, id));
        Assert.Equal(0m, (await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026)).Regels.FirstOrDefault(r => r.Rekening.Nummer == "1600")?.Saldo ?? 0m);
    }

    [Theory]
    [InlineData("1123456781601270", 1)]
    [InlineData("2123456781601270", 0)]
    public async Task Belastingbetaling_met_geldig_kenmerk_boekt_zelf_op_de_vaste_rekening_als_dat_aan_staat(string kenmerk, int geboekt)
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inrichting = app.Dienst<InrichtingDienst>();
        var huidig = await inrichting.Instellingen(wie, id);
        Assert.True((await inrichting.WijzigInstellingen(wie, id, huidig with { Belasting = new Belastinginstellingen(Omzetbelasting: "1500", Automatisch: true) })).IsGelukt);
        var bank = app.Dienst<BankDienst>();
        var tekst = new StreamReader(Afschrift()).ReadToEnd()
            .Replace("CNTP/NL36INGB0007654321/INGBNL2A/Kantoor", "CNTP/NL86INGB0002445588/INGBNL2A/Belasting", StringComparison.Ordinal)
            .Replace("handel Jansen/ZWOLLE////REMI/USTD//Betaling inkoop/", $"dienst/APELDOORN////REMI/USTD//{kenmerk}/", StringComparison.Ordinal);

        await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(tekst)), "ing.mt940");

        // Geldig kenmerk: op 1500 geboekt (de vaste rekening, niet de rekening die het pakket zelf zou kiezen).
        // Een kenmerk met een fout controlecijfer en zonder woorden in de omschrijving: geen herkenning, blijft staan.
        Assert.Equal(geboekt == 1, (await bank.Lijst(wie, id)).All(m => m.Bedrag != -199.65m));
        if (geboekt == 1)
        {
            Assert.Equal(199.65m, Saldo(await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026), "1500"));
            await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
            Assert.Contains(await db.Boekingsregels.Where(r => r.Rekeningnummer == "1500").Select(r => r.Omschrijving).ToListAsync(), o => o == "Omzetbelasting 3e kwartaal 2026");
        }
    }

    [Fact]
    public async Task Motorrijtuigenbelasting_uit_een_kenmerk_in_de_omschrijving_is_een_voorstel_en_wordt_per_voertuig_geleerd()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inrichting = app.Dienst<InrichtingDienst>();
        var huidig = await inrichting.Instellingen(wie, id);
        Assert.True(huidig.Belasting!.Automatisch);
        Assert.Contains("kostenrekening", (await inrichting.WijzigInstellingen(wie, id, huidig with { Belasting = huidig.Belasting! with { Motorrijtuigenbelasting = "1500" } })).Fouten[0], StringComparison.Ordinal);
        Assert.True((await inrichting.WijzigInstellingen(wie, id, huidig with { Belasting = huidig.Belasting! with { Motorrijtuigenbelasting = "4300" } })).IsGelukt);
        var bank = app.Dienst<BankDienst>();
        var tekst = new StreamReader(Afschrift()).ReadToEnd()
            .Replace("CNTP/NL36INGB0007654321/INGBNL2A/Kantoor", "CNTP/NL86INGB0002445588/INGBNL2A/Belasting", StringComparison.Ordinal)
            .Replace("handel Jansen/ZWOLLE////REMI/USTD//Betaling inkoop/", "dienst/APELDOORN////REMI/USTD//8123 4567 8781 2345/", StringComparison.Ordinal);

        await bank.Lees(wie, id, new MemoryStream(Encoding.Latin1.GetBytes(tekst)), "ing.mt940");

        // Niet meteen zelf geboekt (zakelijke of privéauto?): een voorstel op de vaste rekening met de omschrijving klaar.
        var mrb = (await bank.Lijst(wie, id)).Single(m => m.Bedrag == -199.65m);
        Assert.Equal("8123456787812345", mrb.Betalingskenmerk);
        var advies = (await bank.Verwerking(wie, id, mrb.Id))!.Voorstel.Advies;
        Assert.Equal(("4300", false, "Motorrijtuigenbelasting 2026"), (advies.Rekeningnummer, advies.Automatisch, advies.Omschrijving));

        // Geboekt: het leergeheugen onthoudt de keuze voor dit voertuig (niet voor alle betalingen aan de Belastingdienst).
        Assert.True((await bank.OpRekening(wie, id, mrb.Id, "4300", null, "Motorrijtuigenbelasting 2026")).IsGelukt);
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        Assert.Contains(await db.Leerkeuzes.Select(k => k.Sleutel).ToListAsync(), k => k == "B|mrb|12345678781234");
    }

    [Fact]
    public async Task Zonder_lidmaatschap_of_met_alleen_inzien_geen_bank()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        await bank.Lees(beheerder, id, Afschrift(), "ing.mt940");
        var mutatie = (await bank.Lijst(beheerder, id))[0];
        var buiten = await app.Gebruiker("Buiten Staander");
        var inzien = await app.Gebruiker("Inge Inzien");
        await app.Dienst<AdministratieDienst>().ZetLid(id, inzien.Id!.Value, Lidmaatschapsrol.Inzien, beheerder);

        await Assert.ThrowsAsync<GeenToegangException>(() => bank.Lees(buiten, id, Afschrift(), "x.mt940"));
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.Lijst(buiten, id));
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.Verwerking(buiten, id, mutatie.Id));
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.Lees(inzien, id, Afschrift(), "y.mt940"));
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.OpRekening(inzien, id, mutatie.Id, "4900", null, null));
        await Assert.ThrowsAsync<GeenToegangException>(() => bank.Afletteren(inzien, id, mutatie.Id, [Guid.NewGuid()]));
        Assert.Equal(3, (await bank.Lijst(inzien, id)).Count);
    }

    private static decimal Saldo(Boekhouding.Grootboek.Proefbalans proef, string rekening) =>
        proef.Regels.Single(r => r.Rekening.Nummer == rekening).Saldo;
}
