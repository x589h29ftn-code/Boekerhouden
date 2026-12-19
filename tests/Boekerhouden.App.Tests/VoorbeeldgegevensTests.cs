using Boekerhouden.App.Schermen.Gegevens;

namespace Boekerhouden.App.Tests;

/// <summary>
/// De verzonnen gegevens kloppen onderling, en weigeren net als de API wat een rol of werkwijze niet toelaat (laag 4 uit
/// mobiele-app.md §6, zoals de schermen het verwachten).
/// </summary>
public sealed class VoorbeeldgegevensTests
{
    private readonly Testklok klok = new();
    private readonly Voorbeeldgegevens gegevens;

    public VoorbeeldgegevensTests() => gegevens = new Voorbeeldgegevens(klok);

    [Fact]
    public async Task Vier_administraties_met_elk_een_andere_rol_of_werkwijze()
    {
        var lijst = await gegevens.Administraties();
        Assert.Equal(
            ["Ondernemer/BankEnBonnen", "Ondernemer/AlleenUploaden", "AlleenInzien/BankEnBonnen", "AlleenAanleveren/AlleenUploaden"],
            lijst.Select(a => $"{a.Rol}/{a.Werkwijze}"));
    }

    [Fact]
    public async Task Overzicht_sluit_op_facturen_openstaande_posten_en_rekeningen()
    {
        var o = await gegevens.Overzicht(Voorbeeldgegevens.Bakkerij);
        var facturen = await gegevens.Verkoopfacturen(Voorbeeldgegevens.Bakkerij);
        var open = await gegevens.Openstaand(Voorbeeldgegevens.Bakkerij);

        Assert.Equal(facturen.Sum(f => f.Open), o.TeOntvangen);
        Assert.Equal(open.TeOntvangen.Sum(p => p.Open), o.TeOntvangen);
        Assert.Equal(open.TeBetalen.Sum(p => p.Open), o.TeBetalen);
        Assert.Equal(3, o.TeOntvangenVervallen);
        Assert.Equal(o.Maanden.Sum(m => m.Omzet), o.Omzet);
        Assert.Equal(o.Rekeningen.Sum(r => r.Saldo), o.Bank);
        Assert.Equal(o.Bank, o.Liquiditeit[^1]);
    }

    [Fact]
    public async Task Volledigheid_volgt_uit_de_afschriften()
    {
        var v = await gegevens.Volledigheid(Voorbeeldgegevens.Bakkerij);
        var mutaties = await gegevens.Bankmutaties(Voorbeeldgegevens.Bakkerij, Voorbeeldgegevens.BakkerijZakelijk);

        Assert.Equal(("december", 41, 38), (v.Maand, v.Betalingen, v.Compleet));
        Assert.Equal(mutaties.Count(m => m.Stand == Mutatiestand.BonOntbreekt), v.Ontbreekt);
        Assert.True(mutaties.SequenceEqual(mutaties.OrderByDescending(m => m.Datum)), "nieuwste eerst, zoals een afschrift");
    }

    [Fact]
    public async Task Prive_maakt_de_betaling_compleet_en_is_terug_te_draaien()
    {
        var hamer = (await Ontbrekend())[0];

        var prive = await gegevens.ZetPrive(Voorbeeldgegevens.Bakkerij, hamer.Id, true);
        Assert.Equal(Mutatiestand.Prive, prive.Stand);
        Assert.Equal("Privé, geboekt", prive.Gekoppeld);
        Assert.Equal(39, (await gegevens.Volledigheid(Voorbeeldgegevens.Bakkerij)).Compleet);

        var terug = await gegevens.ZetPrive(Voorbeeldgegevens.Bakkerij, hamer.Id, false);
        Assert.Equal(Mutatiestand.BonOntbreekt, terug.Stand);
        Assert.Equal(38, (await gegevens.Volledigheid(Voorbeeldgegevens.Bakkerij)).Compleet);
    }

    [Fact]
    public async Task Een_ontvangst_of_een_betaling_met_factuur_kan_niet_prive()
    {
        var mutaties = await gegevens.Bankmutaties(Voorbeeldgegevens.Bakkerij, Voorbeeldgegevens.BakkerijZakelijk);
        var ontvangst = mutaties.First(m => m.Bedrag > 0);
        var gekoppeld = mutaties.First(m => m.Bedrag < 0 && m.Stand == Mutatiestand.Gekoppeld);

        Assert.False(ontvangst.KanAanvullen);
        Assert.False(gekoppeld.KanAanvullen);
        await Assert.ThrowsAsync<InvalidOperationException>(() => gegevens.ZetPrive(Voorbeeldgegevens.Bakkerij, ontvangst.Id, true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => gegevens.ZetPrive(Voorbeeldgegevens.Bakkerij, gekoppeld.Id, true));
    }

    [Fact]
    public async Task Een_bon_bij_een_betaling_koppelt_hem_en_loopt_door_de_standen()
    {
        var tankstation = (await Ontbrekend())[1];

        var zending = await gegevens.Verstuur(Voorbeeldgegevens.Bakkerij, new NieuweZending(1, Zendingsoort.Inkoop, "Diesel bus", tankstation.Id));
        Assert.Equal(Zendingstand.Versturen, zending.Stand);
        Assert.Equal("Tankstation Rijksweg, 9 dec", zending.Bij);
        Assert.Equal(Mutatiestand.Gekoppeld, (await gegevens.Bankmutaties(Voorbeeldgegevens.Bakkerij, Voorbeeldgegevens.BakkerijZakelijk)).Single(m => m.Id == tankstation.Id).Stand);

        klok.Verder(TimeSpan.FromSeconds(5));
        var geboekt = (await gegevens.Zendingen(Voorbeeldgegevens.Bakkerij)).Single(z => z.Id == zending.Id);
        Assert.Equal(Zendingstand.Geboekt, geboekt.Stand);
        Assert.Equal(("Tankstation Rijksweg", 74.30m, Zendingsoort.Inkoop), (geboekt.Relatie, geboekt.Bedrag, geboekt.Geboekt));
        Assert.Equal(12.90m, geboekt.Btw.Single().Btw);
        Assert.Equal([Zendingstand.Versturen, Zendingstand.Ontvangen, Zendingstand.Herkend, Zendingstand.Geboekt], geboekt.Verloop.Select(v => v.Stand));
    }

    [Fact]
    public async Task Een_vraag_beantwoorden_haalt_hem_weg()
    {
        var vragen = await gegevens.Vragen(Voorbeeldgegevens.Bakkerij);
        var zakelijk = vragen.Single(v => v.Soort == Vraagsoort.Zakelijk);

        await gegevens.Beantwoord(Voorbeeldgegevens.Bakkerij, zakelijk.Id, new Antwoord(Antwoordsoort.Zakelijk));

        Assert.DoesNotContain(await gegevens.Vragen(Voorbeeldgegevens.Bakkerij), v => v.Id == zakelijk.Id);
        Assert.Equal(Zendingstand.Herkend, (await gegevens.Zendingen(Voorbeeldgegevens.Bakkerij)).Single(z => z.Id == zakelijk.Zending).Stand);
    }

    [Fact]
    public async Task Wie_alleen_aanlevert_krijgt_geen_cijfers_en_geen_bank()
    {
        var l = Voorbeeldgegevens.Lunchroom;
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Overzicht(l));
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Verkoopfacturen(l));
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Openstaand(l));
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Bankrekeningen(l));
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Volledigheid(l));
        Assert.NotEmpty(await gegevens.Zendingen(l));
        await gegevens.Verstuur(l, new NieuweZending(1, Zendingsoort.Inkoop, null));
    }

    [Fact]
    public async Task Alleen_uploaden_heeft_geen_bank()
    {
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Bankrekeningen(Voorbeeldgegevens.Schilder));
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Bankmutaties(Voorbeeldgegevens.Schilder, Voorbeeldgegevens.BakkerijZakelijk));
        Assert.NotNull(await gegevens.Overzicht(Voorbeeldgegevens.Schilder));
    }

    [Fact]
    public async Task Alleen_inzien_kijkt_maar_verandert_niets()
    {
        var v = Voorbeeldgegevens.Vastgoed;
        var rekening = (await gegevens.Bankrekeningen(v)).Single();
        var mutatie = (await gegevens.Bankmutaties(v, rekening.Id))[0];

        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.ZetPrive(v, mutatie.Id, true));
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.ZetOpmerking(v, mutatie.Id, "test"));
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Verstuur(v, new NieuweZending(1, Zendingsoort.Inkoop, null)));
    }

    [Fact]
    public async Task Een_onbekende_administratie_of_een_betaling_van_een_ander_bestaat_niet()
    {
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Overzicht(Guid.NewGuid()));
        await Assert.ThrowsAsync<GeenToegangException>(() => gegevens.Vragen(Guid.NewGuid()));

        // De rekening van de bakkerij via de administratie van het vastgoed: geen enkele betaling.
        Assert.Empty(await gegevens.Bankmutaties(Voorbeeldgegevens.Vastgoed, Voorbeeldgegevens.BakkerijZakelijk));
    }

    private async Task<List<Bankmutatie>> Ontbrekend() =>
        [.. (await gegevens.Bankmutaties(Voorbeeldgegevens.Bakkerij, Voorbeeldgegevens.BakkerijZakelijk)).Where(m => m.Stand == Mutatiestand.BonOntbreekt)];
}
