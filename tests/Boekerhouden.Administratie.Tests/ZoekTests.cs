using System.Data.Common;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Het zoekvenster (Ctrl+K): pagina's, relaties, rekeningen, boekingen (boekstuk, omschrijving, factuurnummer of
/// bedrag), vaste activa en administraties; alleen in administraties waarvan de gebruiker lid is.
/// </summary>
public sealed class ZoekTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private async Task<(Uitvoerder Wie, Guid Id)> Administratie()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Zoekwinkel Voorbeeld B.V.");
        var grootboek = app.Dienst<GrootboekDienst>();
        Assert.True((await grootboek.Boek(wie, id, new Journaalpost("MEM", "2026-0001", new(2026, 3, 10), "Aanschaf laptop",
            [new Journaalregel("0200", 1234.56m, "Laptop"), new Journaalregel("1800", -1234.56m, Factuurnummer: "LT-778")]))).IsGelukt);
        Assert.True((await grootboek.Boek(wie, id, new Journaalpost("MEM", "2026-0002", new(2026, 4, 2), "Huur april",
            [new Journaalregel("4100", 950m), new Journaalregel("1800", -950m)]))).IsGelukt);
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            db.Relaties.Add(new Handelsrelatie { Id = Guid.NewGuid(), AdministratieId = id, Code = "KANTJ", Naam = "Kantoorhandel Jansen", Plaats = "Zwolle" });
            await db.SaveChangesAsync();
        }

        var activa = app.Dienst<ActivaDienst>();
        var voorstel = (await activa.Kandidaten(wie, id)).Single(k => k.Rekening == "0200").Voorstel;
        Assert.True((await activa.Bewaar(wie, id, null, voorstel with { Omschrijving = "Laptop Zoekwinkel" })).IsGelukt);
        return (wie, id);
    }

    private Task<IReadOnlyList<Zoekresultaat>> Zoek(Uitvoerder wie, string tekst, Guid? id) => app.Dienst<ZoekDienst>().Zoek(wie, tekst, id);

    [Fact]
    public async Task Vindt_relaties_rekeningen_boekingen_activa_en_paginas()
    {
        var (wie, id) = await Administratie();

        var jansen = Assert.Single(await Zoek(wie, "jansen", id), r => r.Soort == Zoeksoort.Relatie);
        Assert.Equal($"/a/{id}/relaties/KANTJ", jansen.Url);
        Assert.Equal("KANTJ · Zwolle", jansen.Detail);

        var rekening = Assert.Single(await Zoek(wie, "1100", id), r => r.Soort == Zoeksoort.Rekening);
        Assert.Equal($"/a/{id}/grootboek?rekening=1100", rekening.Url);

        // Op boekstuk, omschrijving, factuurnummer en bedrag (ook als 1.234,56 of negatief).
        Assert.Contains(await Zoek(wie, "2026-0002", id), r => r.Soort == Zoeksoort.Boeking && r.Url == $"/a/{id}/boeking/MEM/2026-0002");
        Assert.Contains(await Zoek(wie, "huur", id), r => r.Soort == Zoeksoort.Boeking && r.Titel == "MEM 2026-0002 Huur april");
        Assert.Contains(await Zoek(wie, "lt-778", id), r => r.Soort == Zoeksoort.Boeking && r.Url.EndsWith("/2026-0001", StringComparison.Ordinal));
        foreach (var bedrag in new[] { "1.234,56", "1234,56", "-1234,56" })
        {
            var boeking = Assert.Single(await Zoek(wie, bedrag, id), r => r.Soort == Zoeksoort.Boeking);
            Assert.Equal("10-03-2026 · 1.234,56", boeking.Detail);
        }

        Assert.DoesNotContain(await Zoek(wie, "1234,57", id), r => r.Soort == Zoeksoort.Boeking);

        Assert.Contains(await Zoek(wie, "zoekwinkel", id), r => r.Soort == Zoeksoort.Activum && r.Titel == "Laptop Zoekwinkel");
        Assert.Contains(await Zoek(wie, "zoekwinkel", id), r => r.Soort == Zoeksoort.Administratie && r.Url == $"/a/{id}");

        var pagina = Assert.Single(await Zoek(wie, "kolommen", id), r => r.Soort == Zoeksoort.Pagina);
        Assert.Equal($"/a/{id}/kolommenbalans", pagina.Url);
        Assert.Equal(4, (await Zoek(wie, "verwerken", id)).Count(r => r.Soort == Zoeksoort.Pagina && r.Detail == "Verwerken"));

        // Ook de tabbladen (Inkoop · Geboekt) en de pagina's zonder eigen regel in het menu (proefbalans).
        Assert.Contains(await Zoek(wie, "geboekt", id), r => r.Soort == Zoeksoort.Pagina && r.Url == $"/a/{id}/inkoopboek" && r.Titel == "Inkoop · Geboekt");
        Assert.Contains(await Zoek(wie, "proefbalans", id), r => r.Soort == Zoeksoort.Pagina && r.Url == $"/a/{id}/proefbalans");

        // Ook iets doen: acties op wat je wilt, eerst in de lijst.
        var afschrift = await Zoek(wie, "afschrift", id);
        Assert.Equal((Zoeksoort.Actie, "Bankafschrift inlezen", $"/a/{id}/bank"), (afschrift[0].Soort, afschrift[0].Titel, afschrift[0].Url));
        Assert.Contains(await Zoek(wie, "btw kwartaal", id), r => r.Soort == Zoeksoort.Actie && r.Titel == "Btw-aangifte doen");
        Assert.Contains(await Zoek(wie, "nieuwe factuur", id), r => r.Soort == Zoeksoort.Actie && r.Url == $"/a/{id}/verkoop/nieuw");
        Assert.DoesNotContain(await Zoek(wie, "kolommen", id), r => r.Soort == Zoeksoort.Actie);

        // De volgorde van de groepen: acties en pagina's eerst, administraties laatst.
        var alles = await Zoek(wie, "laptop", id);
        Assert.Equal([.. alles.OrderBy(r => r.Soort)], alles);
        Assert.Empty(await Zoek(wie, "l", id));
    }

    /// <summary>
    /// Een hoofdletter met een accent (vaak uit bankgegevens of een e-factuur): in SQLite maakte lower() alleen A-Z klein,
    /// dus 'Öztürk Bouw' of 'CAFÉ DE KROON' was in de Windows-app met geen enkele zoektekst met een accent te vinden.
    /// </summary>
    [Fact]
    public async Task Vindt_namen_met_een_hoofdletter_met_een_accent()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Één Zoekvoorbeeld B.V.");
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            db.Relaties.Add(new Handelsrelatie { Id = Guid.NewGuid(), AdministratieId = id, Code = "OZTU", Naam = "Öztürk Bouw" });
            db.Relaties.Add(new Handelsrelatie { Id = Guid.NewGuid(), AdministratieId = id, Code = "KROON", Naam = "CAFÉ DE KROON" });
            await db.SaveChangesAsync();
        }

        Assert.True((await app.Dienst<GrootboekDienst>().Boek(wie, id, new Journaalpost("MEM", "2026-0001", new(2026, 3, 10), "ÉÉN JAAR ONDERHOUD",
            [new Journaalregel("4100", 100m), new Journaalregel("1800", -100m)]))).IsGelukt);

        foreach (var tekst in new[] { "öztürk", "Öztürk", "ÖZTÜRK" })
        {
            Assert.Contains(await Zoek(wie, tekst, id), r => r.Soort == Zoeksoort.Relatie && r.Titel == "Öztürk Bouw");
        }

        foreach (var tekst in new[] { "café", "CAFÉ", "Café de" })
        {
            Assert.Contains(await Zoek(wie, tekst, id), r => r.Soort == Zoeksoort.Relatie && r.Titel == "CAFÉ DE KROON");
        }

        Assert.Contains(await Zoek(wie, "één jaar", id), r => r.Soort == Zoeksoort.Boeking && r.Titel == "MEM 2026-0001 ÉÉN JAAR ONDERHOUD");
        Assert.Contains(await Zoek(wie, "één zoek", id), r => r.Soort == Zoeksoort.Administratie && r.Url == $"/a/{id}");
    }

    /// <summary>De relaties op alfabet zoals je ze zoekt, ook in SQLite (dat op tekencode sorteert).</summary>
    [Fact]
    public async Task Gevonden_relaties_staan_op_alfabet()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            foreach (var (code, naam) in new[] { ("Z", "Zeeman Sorteerhuis"), ("E", "Éénhoorn Sorteerhuis"), ("B", "bol Sorteerhuis"), ("A", "Albert Sorteerhuis") })
            {
                db.Relaties.Add(new Handelsrelatie { Id = Guid.NewGuid(), AdministratieId = id, Code = code, Naam = naam });
            }

            await db.SaveChangesAsync();
        }

        Assert.Equal(["Albert Sorteerhuis", "bol Sorteerhuis", "Éénhoorn Sorteerhuis", "Zeeman Sorteerhuis"],
            (await Zoek(wie, "sorteerhuis", id)).Where(r => r.Soort == Zoeksoort.Relatie).Select(r => r.Titel));
    }

    [Fact]
    public async Task Zonder_lidmaatschap_vindt_niemand_iets_in_de_administratie()
    {
        var (_, id) = await Administratie();
        var buiten = await app.Gebruiker("Bert Buiten");

        Assert.Empty(await Zoek(buiten, "jansen", id));
        Assert.Empty(await Zoek(buiten, "1.234,56", id));
        Assert.Empty(await Zoek(buiten, "kolommen", id));
        Assert.Empty(await Zoek(buiten, "zoekwinkel", id));
        Assert.Empty(await Zoek(buiten, "afschrift", id));
    }

    [Fact]
    public async Task Een_lid_dat_alleen_inziet_ziet_geen_paginas_die_het_kantoor_vraagt()
    {
        var (wie, id) = await Administratie();
        var inzien = await app.Gebruiker("Ina Inzien");
        await app.Dienst<AdministratieDienst>().ZetLid(id, inzien.Id!.Value, Lidmaatschapsrol.Inzien, wie);

        Assert.DoesNotContain(await Zoek(inzien, "memoriaal", id), r => r.Soort == Zoeksoort.Pagina);
        Assert.DoesNotContain(await Zoek(inzien, "memoriaal", id), r => r.Soort == Zoeksoort.Actie);
        Assert.Contains(await Zoek(wie, "memoriaal", id), r => r.Soort == Zoeksoort.Actie && r.Titel == "Nieuwe memoriaalboeking");
        Assert.Contains(await Zoek(wie, "memoriaal", id), r => r.Soort == Zoeksoort.Pagina);
        Assert.Contains(await Zoek(inzien, "jansen", id), r => r.Soort == Zoeksoort.Relatie);
        Assert.Contains(await Zoek(inzien, "zoekwinkel", id), r => r.Soort == Zoeksoort.Administratie);
    }
}

/// <summary>Telt de opdrachten naar de database en breekt de zoekopdracht af bij de zoveelste (<see cref="AfbrekenBij"/>).</summary>
public sealed class Zoekafbreker : DbCommandInterceptor
{
    private int teller;

    /// <summary>De zoekopdracht die nu loopt; zonder bron telt er niets.</summary>
    public CancellationTokenSource? Bron { get; set; }

    /// <summary>Bij de hoeveelste opdracht de zoekopdracht afbreken (0: niet).</summary>
    public int AfbrekenBij { get; set; }

    /// <summary>Hoeveel opdrachten er sinds <see cref="Begin"/> naar de database gingen.</summary>
    public int Aantal => Volatile.Read(ref teller);

    public void Begin(CancellationTokenSource bron, int afbrekenBij)
    {
        (Bron, AfbrekenBij) = (bron, afbrekenBij);
        Volatile.Write(ref teller, 0);
    }

    private void Tel()
    {
        if (Bron is { } bron && Interlocked.Increment(ref teller) == AfbrekenBij)
        {
            bron.Cancel();
        }
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Tel();
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Tel();
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Tel();
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Tel();
        return ValueTask.FromResult(result);
    }
}

public sealed class ZoekafbreekFixture : AdministratieFixture
{
    public Zoekafbreker Afbreker { get; } = new();

    protected override void Diensten(IServiceCollection diensten)
    {
        if (IsSqlite)
        {
            diensten.ConfigureDbContext<SqliteAdministratieDbContext>(o => o.AddInterceptors(Afbreker), ServiceLifetime.Singleton);
        }
        else
        {
            diensten.ConfigureDbContext<AdministratieDbContext>(o => o.AddInterceptors(Afbreker), ServiceLifetime.Singleton);
        }
    }
}

/// <summary>
/// Typt de gebruiker verder, dan breekt het zoekvenster de lopende zoekopdracht af, ook midden in het zoeken: daarna
/// gaat er hoogstens nog één opdracht naar de database (die al onderweg was) en komt er geen uitkomst.
/// </summary>
public sealed class ZoekafbreekTests(ZoekafbreekFixture app) : IClassFixture<ZoekafbreekFixture>
{
    [Fact]
    public async Task Een_zoekopdracht_die_halverwege_wordt_afgebroken_stopt()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Afbreekwinkel B.V.");
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            db.Relaties.Add(new Handelsrelatie { Id = Guid.NewGuid(), AdministratieId = id, Code = "AFBR", Naam = "Afbreekhandel Jansen" });
            await db.SaveChangesAsync();
        }

        var zoeken = app.Dienst<ZoekDienst>();
        var afbreker = app.Afbreker;
        int totaal;
        using (var heel = new CancellationTokenSource())
        {
            afbreker.Begin(heel, 0);
            Assert.Contains(await zoeken.Zoek(wie, "afbreek", id, heel.Token), r => r.Soort == Zoeksoort.Relatie);
            totaal = afbreker.Aantal;
        }

        Assert.True(totaal >= 6, $"maar {totaal} opdrachten");
        var fouten = new List<string>();
        for (var bij = 1; bij <= totaal; bij++)
        {
            using var bron = new CancellationTokenSource();
            afbreker.Begin(bron, bij);
            try
            {
                await zoeken.Zoek(wie, "afbreek", id, bron.Token);
                fouten.Add($"afgebroken bij opdracht {bij}: toch een uitkomst");
            }
            catch (OperationCanceledException)
            {
                // Zo hoort het.
            }

            if (afbreker.Aantal > bij + 1)
            {
                fouten.Add($"afgebroken bij opdracht {bij}: daarna nog {afbreker.Aantal - bij} opdrachten");
            }
        }

        afbreker.Bron = null;
        Assert.Empty(fouten);
    }
}
