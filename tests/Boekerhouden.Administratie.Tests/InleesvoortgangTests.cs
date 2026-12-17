using Boekerhouden.Administratie.Components.Gedeeld;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Components.Forms;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De voortgang van het inlezen (rechtsonder): hoeveel er binnen is en wat er met elk bestand gebeurde. In de browser:
/// <c>scripts/ui/inslepen.js</c>.
/// </summary>
public sealed class InleesvoortgangTests
{
    [Fact]
    public void Een_ronde_telt_per_toestand_en_rondt_af()
    {
        var voortgang = new Inleesvoortgang();
        var meldingen = 0;
        voortgang.Gewijzigd += () => meldingen++;

        var ronde = voortgang.Begin("inkoopfacturen", ["a.pdf", "b.pdf", "c.xml", "d.pdf"]);
        Assert.Same(ronde, voortgang.Huidig);
        Assert.Equal("Inlezen: 0 van 4", ronde.Titel);

        voortgang.Bezig(ronde, 0);
        Assert.Equal(Inleestoestand.Bezig, ronde.Bestanden[0].Toestand);
        voortgang.Klaar(ronde, 0, Inleestoestand.Geboekt, "a.pdf is automatisch geboekt.", "/a/x/inkoop/1");
        voortgang.Klaar(ronde, 1, Inleestoestand.TeVerwerken, "b.pdf: kies een rekening.");
        voortgang.Klaar(ronde, 2, Inleestoestand.Dubbel, "c.xml is al ingelezen.");
        Assert.Equal("Inlezen: 3 van 4", ronde.Titel);
        Assert.True(ronde.HeeftAandacht);

        // Het laatste bestand kwam niet aan de beurt (afgebroken): niet ingelezen, niet stil verdwenen.
        voortgang.Afronden(ronde);
        Assert.True(ronde.IsAfgerond);
        Assert.Equal(Inleestoestand.Mislukt, ronde.Bestanden[3].Toestand);
        Assert.Equal("4 inkoopfacturen binnen", ronde.Titel);
        Assert.Equal("1 automatisch geboekt, 1 te verwerken, 1 al ingelezen, 1 niet ingelezen", ronde.Samenvatting);
        Assert.Equal("/a/x/inkoop/1", ronde.Bestanden[0].Adres);
        Assert.Equal(6, meldingen);
    }

    [Fact]
    public void Een_ronde_zonder_problemen_heeft_geen_aandacht_nodig_en_een_nieuwe_ronde_vervangt_de_oude()
    {
        var voortgang = new Inleesvoortgang();
        var eerste = voortgang.Begin("verkoopfacturen", ["a.xml"]);
        voortgang.Klaar(eerste, 0, Inleestoestand.Geboekt, null);
        voortgang.Afronden(eerste);
        Assert.False(eerste.HeeftAandacht);
        Assert.Equal("1 verkoopfactuur binnen", eerste.Titel);

        var tweede = voortgang.Begin("documenten", ["b.pdf"]);
        Assert.NotEqual(eerste.Nummer, tweede.Nummer);

        // Het vanzelf sluiten van de eerste kaart sluit de tweede niet; een late melding van de eerste ook niet.
        voortgang.Sluit(eerste.Nummer);
        Assert.Same(tweede, voortgang.Huidig);
        var meldingen = 0;
        voortgang.Gewijzigd += () => meldingen++;
        voortgang.Klaar(eerste, 0, Inleestoestand.Mislukt, null);
        Assert.Equal(0, meldingen);

        voortgang.Sluit();
        Assert.Null(voortgang.Huidig);
    }

    [Fact]
    public void De_toestand_volgt_uit_de_uitkomst_van_het_inlezen()
    {
        var d = Guid.NewGuid();
        Assert.Equal(Inleestoestand.Geboekt, Inleesvoortgang.Toestand(new Inleesuitkomst(d, Documentstatus.Geboekt, "")));
        Assert.Equal(Inleestoestand.TeVerwerken, Inleesvoortgang.Toestand(new Inleesuitkomst(d, Documentstatus.TeVerwerken, "")));
        Assert.Equal(Inleestoestand.Nakijken, Inleesvoortgang.Toestand(new Inleesuitkomst(d, Documentstatus.TeVerwerken, "", NietHerkend: true)));
        Assert.Equal(Inleestoestand.Dubbel, Inleesvoortgang.Toestand(new Inleesuitkomst(d, Documentstatus.Geboekt, "", Dubbel: true)));
        Assert.Equal(Inleestoestand.Mislukt, Inleesvoortgang.Toestand(new Inleesuitkomst(d, Documentstatus.Quarantaine, "")));
        Assert.Equal(Inleestoestand.Mislukt, Inleesvoortgang.Toestand(new Inleesuitkomst(null, null, "te groot")));

        Assert.Equal(Inleestoestand.Geboekt, Inleesvoortgang.Toestand(new Verkoopinleesuitkomst(d, true, "")));
        Assert.Equal(Inleestoestand.TeVerwerken, Inleesvoortgang.Toestand(new Verkoopinleesuitkomst(d, false, "")));
        Assert.Equal(Inleestoestand.Dubbel, Inleesvoortgang.Toestand(new Verkoopinleesuitkomst(d, false, "", Dubbel: true)));
        Assert.Equal(Inleestoestand.Mislukt, Inleesvoortgang.Toestand(new Verkoopinleesuitkomst(null, false, "besmet")));
    }

    [Fact]
    public void De_ring_heeft_per_toestand_een_aansluitend_segment()
    {
        var voortgang = new Inleesvoortgang();
        var ronde = voortgang.Begin("inkoopfacturen", ["a", "b", "c", "d"]);
        voortgang.Klaar(ronde, 0, Inleestoestand.Geboekt, null);
        voortgang.Klaar(ronde, 1, Inleestoestand.Geboekt, null);
        voortgang.Klaar(ronde, 2, Inleestoestand.Dubbel, null);

        var segmenten = Inleesvoortganghouder.Segmenten(ronde).ToList();
        var omtrek = 2 * Math.PI * 20;
        Assert.Equal([Inleestoestand.Geboekt, Inleestoestand.Dubbel], segmenten.Select(s => s.Toestand));
        Assert.Equal(omtrek / 2, segmenten[0].Lengte, 6);
        Assert.Equal(segmenten[0].Lengte, segmenten[1].Begin, 6);
        Assert.Equal(omtrek * 3 / 4, segmenten.Sum(s => s.Lengte), 6);
        Assert.Empty(Inleesvoortganghouder.Segmenten(voortgang.Begin("documenten", [])));

        // Het bestand dat aan de beurt is, krijgt een (pulserend) stukje achter wat al klaar is.
        var bezig = voortgang.Begin("inkoopfacturen", ["a", "b"]);
        voortgang.Klaar(bezig, 0, Inleestoestand.TeVerwerken, null);
        voortgang.Bezig(bezig, 1);
        var metBezig = Inleesvoortganghouder.Segmenten(bezig).ToList();
        Assert.Equal([Inleestoestand.TeVerwerken, Inleestoestand.Bezig], metBezig.Select(s => s.Toestand));
        Assert.Equal(omtrek / 2, metBezig[1].Begin, 6);
    }

    [Fact]
    public void Het_balkje_telt_even_lang_af_als_de_kaart_blijft_staan()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        var css = File.ReadAllText(Path.Combine(map!.FullName, "src", "Boekerhouden.Administratie", "wwwroot", "administratie.css"));
        Assert.Contains($"animation: iv-aftellen {Inleesvoortganghouder.Zichtbaar.TotalSeconds}s linear", css, StringComparison.Ordinal);
        Assert.Contains("@media (prefers-reduced-motion: reduce)", css, StringComparison.Ordinal);
    }

    [Fact]
    public void De_reden_staat_zonder_de_bestandsnaam_ervoor()
    {
        Assert.Equal("er is geen bankdagboek.", new Inleesbestand("a.sta", Inleestoestand.Mislukt, "a.sta: er is geen bankdagboek.").Reden);
        Assert.Equal("leeg.pdf is leeg en niet ingelezen.", new Inleesbestand("leeg.pdf", Inleestoestand.Mislukt, "leeg.pdf is leeg en niet ingelezen.").Reden);
        Assert.Null(new Inleesbestand("x.pdf").Reden);
    }

    [Fact]
    public void Te_veel_bestanden_tegelijk_worden_gemeld_niet_weggegooid()
    {
        Assert.Equal("Niet ingelezen: hoogstens 250 bestanden tegelijk; lees de rest daarna in.", Inleesvoortgang.TeVeel(250));

        // GetMultipleFiles(20) gooit bij 21 bestanden (de bankpagina bleef dan op "bezig" staan); Alle geeft ze allemaal.
        var bestanden = Enumerable.Range(1, 21).Select(i => (IBrowserFile)new Bestand($"afschrift-{i}.sta")).ToList();
        var e = new InputFileChangeEventArgs(bestanden);
        Assert.Throws<InvalidOperationException>(() => e.GetMultipleFiles(20));
        Assert.Equal(21, Inleesvoortgang.Alle(e).Count);
    }

    [Fact]
    public void Geen_pagina_vraagt_een_begrensd_aantal_bestanden_op()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        var bron = Path.Combine(map!.FullName, "src", "Boekerhouden.Administratie", "Components");
        foreach (var bestand in Directory.EnumerateFiles(bron, "*.razor", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain("GetMultipleFiles(", File.ReadAllText(bestand), StringComparison.Ordinal);
        }
    }

    private sealed record Bestand(string Name) : IBrowserFile
    {
        public DateTimeOffset LastModified => DateTimeOffset.MinValue;

        public long Size => 0;

        public string ContentType => "text/plain";

        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) => new MemoryStream();
    }
}
