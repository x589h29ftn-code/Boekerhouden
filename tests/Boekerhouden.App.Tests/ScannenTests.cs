using Boekerhouden.App.Schermen.Gegevens;
using Boekerhouden.App.Schermen.Onderdelen;
using Boekerhouden.App.Schermen.Paginas;

namespace Boekerhouden.App.Tests;

/// <summary>Scannen: de toestemming voor de camera, de pagina's van een zending en het bijsnijden (mobiele-app.md §7b).</summary>
public sealed class ScannenTests
{
    [Fact]
    public async Task De_camera_wordt_pas_gevraagd_als_de_klant_toestaat()
    {
        var apparaat = new VoorbeeldApparaat();

        Assert.Equal(Toestemming.NogNietGevraagd, await apparaat.Camera());
        Assert.Equal(Toestemming.Toegestaan, await apparaat.VraagCamera());
        Assert.Equal(Toestemming.Toegestaan, await apparaat.Camera());
    }

    [Fact]
    public async Task Geweigerd_vraagt_het_systeem_niet_nog_eens_alleen_de_instellingen_helpen()
    {
        var apparaat = new VoorbeeldApparaat();
        apparaat.ZetCamera(Toestemming.Geweigerd);

        Assert.Equal(Toestemming.Geweigerd, await apparaat.VraagCamera());
        await apparaat.OpenInstellingen();
        Assert.Equal(Toestemming.Toegestaan, await apparaat.Camera());
    }

    [Fact]
    public async Task Kiezen_geeft_een_foto_of_een_bestand_zonder_toestemming()
    {
        var apparaat = new VoorbeeldApparaat();

        var foto = Assert.Single(await apparaat.Kies(Paginabron.Fotobibliotheek));
        var bestand = Assert.Single(await apparaat.Kies(Paginabron.Bestand));

        Assert.True(new Pagina(foto.Bron, foto.Naam, null).IsFoto);
        Assert.False(new Pagina(bestand.Bron, bestand.Naam, null).IsFoto);
        Assert.Equal(Toestemming.NogNietGevraagd, await apparaat.Camera());
    }

    [Fact]
    public void Een_zending_heeft_hoogstens_twintig_paginas_en_begin_maakt_hem_leeg()
    {
        var sessie = new Scansessie();
        var mutatie = Guid.NewGuid();
        sessie.Begin(mutatie: mutatie);

        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(i, sessie.Voegtoe(new Pagina(Paginabron.Camera, $"Foto {i + 1}", Pagina.Gevonden)));
        }

        Assert.Throws<InvalidOperationException>(() => sessie.Voegtoe(new Pagina(Paginabron.Camera, "Foto 21", Pagina.Gevonden)));
        Assert.True(sessie.HoortBij(null, mutatie));
        Assert.False(sessie.HoortBij(null, null));

        sessie.Begin();
        Assert.Empty(sessie.Paginas);
        Assert.Null(sessie.Mutatie);
    }

    [Fact]
    public void Vervangen_en_verwijderen_houden_de_volgorde()
    {
        var sessie = new Scansessie();
        sessie.Voegtoe(new Pagina(Paginabron.Camera, "Foto 1", Pagina.Gevonden));
        sessie.Voegtoe(new Pagina(Paginabron.Bestand, "factuur.pdf", null));
        sessie.Voegtoe(new Pagina(Paginabron.Camera, "Foto 2", Pagina.Gevonden));

        sessie.Vervang(0, sessie.Paginas[0] with { Draaiing = 1, Filter = Scanfilter.ZwartWit });
        sessie.Verwijder(1);

        Assert.Equal(["Foto 1", "Foto 2"], sessie.Paginas.Select(p => p.Naam));
        Assert.Equal((1, Scanfilter.ZwartWit), (sessie.Paginas[0].Draaiing, sessie.Paginas[0].Filter));
    }

    [Fact]
    public void De_hoeken_gaan_als_tekst_naar_het_script_en_terug()
    {
        var tekst = Bijsnijden.Tekst(Pagina.Gevonden);

        Assert.Equal("0.257,0.198;0.707,0.184;0.743,0.802;0.293,0.816", tekst);
        Assert.Equal(Pagina.Gevonden, Bijsnijden.Lees(tekst));
        Assert.Equal(Pagina.Heel, Bijsnijden.Lees(Bijsnijden.Tekst(Pagina.Heel)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0.1,0.1;0.9,0.1;0.9,0.9")]
    [InlineData("a,b;0.9,0.1;0.9,0.9;0.1,0.9")]
    public void Onleesbare_hoeken_worden_de_gevonden_randen(string tekst) =>
        Assert.Equal(Pagina.Gevonden, Bijsnijden.Lees(tekst));

    [Fact]
    public void Hoeken_buiten_de_foto_komen_op_de_rand()
    {
        var hoeken = Bijsnijden.Lees("-0.2,0.1;1.4,0.1;0.9,2;0.1,0.9");

        Assert.Equal(new Hoekpunt(0, 0.1), hoeken[0]);
        Assert.Equal(new Hoekpunt(1, 0.1), hoeken[1]);
        Assert.Equal(new Hoekpunt(0.9, 1), hoeken[2]);
    }
}

/// <summary>Vegen in de bank: wat links en rechts doet, kiest de klant zelf (Meer, Vegen in de bank).</summary>
public sealed class VegenTests
{
    [Fact]
    public async Task Standaard_rechts_prive_en_links_een_foto_en_de_keuze_blijft_bewaard()
    {
        var gegevens = new Voorbeeldgegevens(new Testklok());

        Assert.Equal(new Voorkeuren(Veegactie.Prive, Veegactie.FotoMaken), await gegevens.Voorkeuren());

        await gegevens.BewaarVoorkeuren(new Voorkeuren(Veegactie.Uploaden, Veegactie.Niets));
        Assert.Equal(new Voorkeuren(Veegactie.Uploaden, Veegactie.Niets), await gegevens.Voorkeuren());
    }

    [Theory]
    [InlineData(Veegactie.Prive, "prive", "Privé")]
    [InlineData(Veegactie.FotoMaken, "foto", "Foto")]
    [InlineData(Veegactie.Uploaden, "uploaden", "Uploaden")]
    [InlineData(Veegactie.Niets, null, "")]
    public void Elke_actie_heeft_een_kleur_een_icoon_en_een_woord(Veegactie actie, string? code, string label)
    {
        Assert.Equal(code, Veegweergave.Code(actie));
        Assert.Equal(label, Veegweergave.Label(actie));
        Assert.False(string.IsNullOrEmpty(Veegweergave.Icoon(actie)));
        Assert.False(string.IsNullOrEmpty(Veegweergave.Keuze(actie)));
    }

    [Fact]
    public void Een_betaling_die_al_prive_is_veeg_je_terug()
    {
        Assert.Equal("Niet privé", Veegweergave.Label(Veegactie.Prive, alPrive: true));
        Assert.Equal("Foto", Veegweergave.Label(Veegactie.FotoMaken, alPrive: true));
    }
}
