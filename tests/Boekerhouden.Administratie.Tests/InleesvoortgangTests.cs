using System.Collections.Concurrent;
using Boekerhouden.Administratie.Components.Gedeeld;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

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

        var deel = voortgang.Begin("inkoopfacturen", ["a.pdf", "b.pdf", "c.xml", "d.pdf"]);
        var ronde = deel.Ronde;
        Assert.Same(ronde, voortgang.Huidig);
        Assert.Equal("Inlezen: 0 van 4", ronde.Titel);

        voortgang.Bezig(deel, 0);
        Assert.Equal(Inleestoestand.Bezig, ronde.Bestanden[0].Toestand);
        voortgang.Klaar(deel, 0, Inleestoestand.Geboekt, "a.pdf is automatisch geboekt.", "/a/x/inkoop/1");
        voortgang.Klaar(deel, 1, Inleestoestand.TeVerwerken, "b.pdf: kies een rekening.");
        voortgang.Klaar(deel, 2, Inleestoestand.Dubbel, "c.xml is al ingelezen.");
        Assert.Equal("Inlezen: 3 van 4", ronde.Titel);
        Assert.True(ronde.HeeftAandacht);

        // Het laatste bestand kwam niet aan de beurt (afgebroken): niet ingelezen, niet stil verdwenen.
        voortgang.Afronden(deel);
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
        var eersteDeel = voortgang.Begin("verkoopfacturen", ["a.xml"]);
        var eerste = eersteDeel.Ronde;
        voortgang.Klaar(eersteDeel, 0, Inleestoestand.Geboekt, null);
        voortgang.Afronden(eersteDeel);
        Assert.False(eerste.HeeftAandacht);
        Assert.Equal("1 verkoopfactuur binnen", eerste.Titel);

        var tweede = voortgang.Begin("documenten", ["b.pdf"]).Ronde;
        Assert.NotEqual(eerste.Nummer, tweede.Nummer);

        // Het vanzelf sluiten van de eerste kaart sluit de tweede niet; een late melding van de eerste ook niet.
        voortgang.Sluit(eerste.Nummer);
        Assert.Same(tweede, voortgang.Huidig);
        var meldingen = 0;
        voortgang.Gewijzigd += () => meldingen++;
        voortgang.Klaar(eersteDeel, 0, Inleestoestand.Mislukt, null);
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
        var deel = voortgang.Begin("inkoopfacturen", ["a", "b", "c", "d"]);
        voortgang.Klaar(deel, 0, Inleestoestand.Geboekt, null);
        voortgang.Klaar(deel, 1, Inleestoestand.Geboekt, null);
        voortgang.Klaar(deel, 2, Inleestoestand.Dubbel, null);

        var segmenten = Inleesvoortganghouder.Segmenten(deel.Ronde).ToList();
        var omtrek = 2 * Math.PI * 20;
        Assert.Equal([Inleestoestand.Geboekt, Inleestoestand.Dubbel], segmenten.Select(s => s.Toestand));
        Assert.Equal(omtrek / 2, segmenten[0].Lengte, 6);
        Assert.Equal(segmenten[0].Lengte, segmenten[1].Begin, 6);
        Assert.Equal(omtrek * 3 / 4, segmenten.Sum(s => s.Lengte), 6);
        Assert.Empty(Inleesvoortganghouder.Segmenten(new Inleesvoortgang().Begin("documenten", []).Ronde));

        // Het bestand dat aan de beurt is, krijgt een (pulserend) stukje achter wat al klaar is.
        var bezig = new Inleesvoortgang();
        var metEen = bezig.Begin("inkoopfacturen", ["a", "b"]);
        bezig.Klaar(metEen, 0, Inleestoestand.TeVerwerken, null);
        bezig.Bezig(metEen, 1);
        var metBezig = Inleesvoortganghouder.Segmenten(metEen.Ronde).ToList();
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

    [Fact]
    public void Wat_er_tijdens_een_ronde_bij_komt_sluit_aan_ook_als_de_kaart_dicht_was()
    {
        var voortgang = new Inleesvoortgang();
        var eerste = voortgang.Begin("inkoopfacturen", ["a.pdf"]);
        var ronde = eerste.Ronde;
        voortgang.Sluit();
        Assert.Null(voortgang.Huidig);

        // Op een andere pagina nog eens gesleept terwijl de eerste ronde loopt: dezelfde kaart, weer open.
        var tweede = voortgang.Begin("inkoopfacturen", ["b.pdf", "c.pdf"]);
        Assert.Same(ronde, tweede.Ronde);
        Assert.Same(ronde, voortgang.Huidig);
        Assert.Equal((1, 2), (tweede.Begin, tweede.Aantal));
        Assert.Equal("Inlezen: 0 van 3", ronde.Titel);
        voortgang.Klaar(tweede, 1, Inleestoestand.Geboekt, null);
        Assert.Equal(Inleestoestand.Geboekt, ronde.Bestanden[2].Toestand);
        Assert.Throws<ArgumentOutOfRangeException>(() => voortgang.Klaar(tweede, 2, Inleestoestand.Geboekt, null));

        // Het eerste deel klaar: de ronde nog niet, en de bestanden van het tweede wachten nog (niet afgebroken).
        voortgang.Afronden(eerste);
        Assert.False(ronde.IsAfgerond);
        Assert.Equal(Inleestoestand.Mislukt, ronde.Bestanden[0].Toestand);
        Assert.Equal(Inleestoestand.Wacht, ronde.Bestanden[1].Toestand);
        voortgang.Afronden(tweede);
        voortgang.Afronden(tweede);
        Assert.True(ronde.IsAfgerond);
        Assert.Equal("3 inkoopfacturen binnen", ronde.Titel);

        // Daarna begint er een nieuwe ronde.
        Assert.NotSame(ronde, voortgang.Begin("verkoopfacturen", ["d.xml"]).Ronde);
    }

    [Fact]
    public void Een_pagina_die_tijdens_de_ronde_openging_hoort_dat_die_klaar_is()
    {
        // De gebruiker ging tijdens het inlezen naar een andere pagina: die laadt na de ronde opnieuw als er iets van de
        // ronde op staat, en de zijbalk telt opnieuw. Ook als de kaart intussen dicht was.
        var voortgang = new Inleesvoortgang();
        var afgerond = new List<Inleesronde>();
        voortgang.Afgerond += afgerond.Add;
        Assert.Null(voortgang.Lopend);

        var eerste = voortgang.Begin("inkoopfacturen", ["a.pdf", "b.pdf"]);
        var ronde = eerste.Ronde;
        Assert.Same(ronde, voortgang.Lopend);
        voortgang.Sluit();
        Assert.Same(ronde, voortgang.Lopend);

        var tweede = voortgang.Begin("verkoopfacturen", ["c.xml"]);
        voortgang.Klaar(eerste, 0, Inleestoestand.Geboekt, null, "/a/x/inkoop/1");
        voortgang.Klaar(eerste, 1, Inleestoestand.Mislukt, "b.pdf is leeg en niet ingelezen.");
        voortgang.Afronden(eerste);
        Assert.Empty(afgerond);
        Assert.Same(ronde, voortgang.Lopend);

        voortgang.Klaar(tweede, 0, Inleestoestand.TeVerwerken, null, "/a/x/verkoop/2", "verkoop");
        voortgang.Afronden(tweede);
        voortgang.Afronden(tweede);
        Assert.Equal([ronde], afgerond);
        Assert.Null(voortgang.Lopend);

        // Welke pagina's het raakt: de werklijst waar een bestand heen ging, niet een pagina die er alleen op lijkt.
        Assert.True(ronde.Raakt("/a/x/inkoop"));
        Assert.True(ronde.Raakt("/A/X/Verkoop"));
        Assert.True(ronde.Raakt("/a/x/inkoop/1"));
        Assert.False(ronde.Raakt("/a/x/inkoo"));
        Assert.False(ronde.Raakt("/a/x/bank"));
        Assert.False(ronde.Raakt("/a/y/inkoop"));
        Assert.False(ronde.Raakt("/a/x/verkoop/maken"));
    }

    [Fact]
    public async Task Een_tweede_keer_slepen_tijdens_het_inlezen_komt_op_dezelfde_kaart_en_wacht_op_zijn_beurt()
    {
        var voortgang = new Inleesvoortgang();
        var aanDeBeurt = new TaskCompletionSource();
        var verder = new TaskCompletionSource();
        var volgorde = new ConcurrentQueue<string>();
        var eerste = voortgang.Lees("inkoopfacturen", new Keuze(("a.pdf", [1]), ("b.pdf", [2])), 250, 100,
            async (bestand, _) =>
            {
                volgorde.Enqueue(bestand.Name);
                aanDeBeurt.TrySetResult();
                await verder.Task;
                return bestand.Name;
            },
            (_, naam) => new Inleesuitslag(Inleestoestand.Geboekt, naam));
        await aanDeBeurt.Task;

        // Intussen op Verkoop een factuur losgelaten: die wacht, op dezelfde kaart.
        var tweede = voortgang.Lees("verkoopfacturen", new Keuze(("c.xml", [3])), 250, 100,
            (bestand, _) =>
            {
                volgorde.Enqueue(bestand.Name);
                return Task.FromResult(bestand.Name);
            },
            (_, naam) => new Inleesuitslag(Inleestoestand.TeVerwerken, naam));
        var ronde = voortgang.Huidig!;
        Assert.Equal(3, ronde.Totaal);
        Assert.Equal("documenten", ronde.Wat);
        Assert.Equal(Inleestoestand.Wacht, ronde.Bestanden[2].Toestand);
        Assert.Equal(["a.pdf"], volgorde);

        verder.SetResult();
        await Task.WhenAll(eerste, tweede);
        Assert.Equal(["a.pdf", "b.pdf", "c.xml"], volgorde);
        Assert.True(ronde.IsAfgerond);
        Assert.Equal("3 documenten binnen", ronde.Titel);
        Assert.Equal("2 automatisch geboekt, 1 te verwerken", ronde.Samenvatting);
    }

    [Fact]
    public async Task Het_zware_werk_loopt_niet_op_de_draad_van_het_venster()
    {
        // In de Windows-app is de draad van de schermen die van het venster, en SQLite is daar synchroon: herkennen en
        // boeken daarop liet het venster per bestand hangen. De kaart bijwerken gebeurt wel weer op die draad.
        using var venster = new Vensterdraad();
        var voortgang = new Inleesvoortgang();
        var verwerkt = new ConcurrentBag<int>();
        var getoond = new ConcurrentBag<int>();
        await venster.Voer(() => voortgang.Lees("inkoopfacturen", new Keuze(("a.pdf", [1]), ("b.pdf", [2])), 250, 100,
            (bestand, _) =>
            {
                verwerkt.Add(Environment.CurrentManagedThreadId);
                return Task.FromResult(bestand.Name);
            },
            (_, naam) =>
            {
                getoond.Add(Environment.CurrentManagedThreadId);
                return new Inleesuitslag(Inleestoestand.TeVerwerken, naam);
            }));

        Assert.Equal(2, verwerkt.Count);
        Assert.DoesNotContain(venster.Id, verwerkt);
        Assert.Equal([venster.Id, venster.Id], getoond);
        Assert.True(voortgang.Huidig!.IsAfgerond);
    }

    [Fact]
    public async Task Een_te_groot_of_onleesbaar_bestand_wordt_gemeld_en_de_rest_leest_door()
    {
        var voortgang = new Inleesvoortgang();
        var keuze = new Keuze(("groot.pdf", new byte[101]), ("weg.pdf", null), ("goed.pdf", [1]), ("te-veel.pdf", [2]));
        await voortgang.Lees("inkoopfacturen", keuze, 3, 100,
            (bestand, inhoud) => Task.FromResult(inhoud.Length),
            (bestand, lengte) => new Inleesuitslag(Inleestoestand.TeVerwerken, $"{bestand.Name}: {lengte} byte"));

        var ronde = voortgang.Huidig!;
        Assert.Equal(
            [
                (Inleestoestand.Mislukt, "groot.pdf is groter dan 0 MB en is niet ingelezen."),
                (Inleestoestand.Mislukt, "weg.pdf kon niet worden gelezen en is niet ingelezen; lees hem nog eens in."),
                (Inleestoestand.TeVerwerken, "goed.pdf: 1 byte"),
                (Inleestoestand.Mislukt, Inleesvoortgang.TeVeel(3)),
            ],
            ronde.Bestanden.Select(b => (b.Toestand, b.Melding)));
        Assert.True(ronde.IsAfgerond);
    }

    [Fact]
    public async Task Is_de_browser_weg_dan_stopt_de_ronde_en_staat_de_rest_als_niet_ingelezen()
    {
        var voortgang = new Inleesvoortgang();
        var keuze = new Keuze(("a.pdf", [1]), ("b.pdf", [2]), ("c.pdf", [3])) { Fout = i => i == 1 ? new JSDisconnectedException("weg") : null };
        var verwerkt = 0;
        await voortgang.Lees("inkoopfacturen", keuze, 250, 100,
            (_, _) => Task.FromResult(Interlocked.Increment(ref verwerkt)),
            (_, _) => new Inleesuitslag(Inleestoestand.Geboekt, null));

        var ronde = voortgang.Huidig!;
        Assert.Equal(1, verwerkt);
        Assert.Equal([Inleestoestand.Geboekt, Inleestoestand.Mislukt, Inleestoestand.Mislukt], ronde.Bestanden.Select(b => b.Toestand));
        Assert.Equal("Niet ingelezen: het inlezen is afgebroken.", ronde.Bestanden[2].Melding);
        Assert.True(ronde.IsAfgerond);
    }

    [Fact]
    public void Inlezen_leest_niet_uit_het_veld_van_de_pagina()
    {
        // Het veld van de pagina is weg zodra de gebruiker tijdens het inlezen naar een andere pagina gaat: de rondes
        // lezen de bestanden die de browser vasthield (Bestandskeuze), via BijKeuze van het sleepvlak.
        var bron = Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components");
        foreach (var pagina in new[] { "Pages/InkoopPagina.razor", "Pages/VerkoopPagina.razor", "Pages/BankPagina.razor", "Gedeeld/Overalinlezen.razor" })
        {
            var tekst = File.ReadAllText(Path.Combine(bron, pagina));
            Assert.Contains("BijKeuze=\"LeesIn\"", tekst, StringComparison.Ordinal);
            Assert.DoesNotContain("bestand.OpenReadStream(", tekst, StringComparison.Ordinal);
        }

        // Een afschrift lezen (en het saldo aansluiten) loopt buiten de draad van het venster, net als in de ronde.
        Assert.Contains("Task.Run(() => Bank.Lees(", File.ReadAllText(Path.Combine(bron, "Pages", "BankPagina.razor")), StringComparison.Ordinal);
    }

    [Fact]
    public void Een_auditfile_en_een_loonjournaal_lezen_niet_op_de_draad_van_het_venster()
    {
        // In de Windows-app is de draad van de schermen die van het venster, en SQLite is daar synchroon: een auditfile
        // van tienduizenden mutaties of een gescand loonjournaal hield het venster anders vast ("Reageert niet").
        var bron = Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages");
        Assert.Contains("Task.Run(() => Auditfiles.LeesIn(", File.ReadAllText(Path.Combine(bron, "AdministratieNieuw.razor")), StringComparison.Ordinal);
        Assert.Contains("Task.Run(() => Loonjournaal.Lees(", File.ReadAllText(Path.Combine(bron, "MemoriaalPagina.razor")), StringComparison.Ordinal);
    }

    [Fact]
    public void Opnieuw_herkennen_loopt_niet_op_de_draad_van_het_venster()
    {
        // Alle facturen of mutaties in Te verwerken opnieuw herkennen (en boeken): in de Windows-app hing het venster
        // daar anders op, en de stand ("bezig: 40 van 300") kwam pas na afloop in beeld.
        var bron = Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages");
        var inkoop = File.ReadAllText(Path.Combine(bron, "InkoopPagina.razor"));
        Assert.Contains("Task.Run(() => Inkoop.VerwerkOpnieuw(", inkoop, StringComparison.Ordinal);
        Assert.DoesNotContain("await Inkoop.VerwerkOpnieuw(", inkoop, StringComparison.Ordinal);
        var bank = File.ReadAllText(Path.Combine(bron, "BankPagina.razor"));
        Assert.Contains("Task.Run(() => Bank.VerwerkOpnieuw(", bank, StringComparison.Ordinal);
        Assert.DoesNotContain("await Bank.VerwerkOpnieuw(", bank, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_leeg_bestand_is_leeg_niet_onleesbaar()
    {
        // Een lege stroom uit de browser gaf een fout: dan meldde de kaart "kon niet worden gelezen" in plaats van "leeg".
        await using var keuze = new Bestandskeuze([new Bestand("leeg.pdf"), new Bestand("factuur.pdf", 10)], new Browserbestanden());
        var leeg = await keuze.Lees(0, 100);
        Assert.NotNull(leeg);
        Assert.Empty(leeg);
        Assert.Null(await keuze.Lees(1, 100));
        Assert.Null(await keuze.Lees(1, 5));
    }

    private static string Repository()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("De map van de repository is niet gevonden.");
    }

    private sealed record Bestand(string Name, long Size = 0) : IBrowserFile
    {
        public DateTimeOffset LastModified => DateTimeOffset.MinValue;

        public string ContentType => "text/plain";

        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) => new MemoryStream();
    }

    /// <summary>Gekozen bestanden; zonder inhoud is een bestand niet (meer) te lezen.</summary>
    private sealed class Keuze(params (string Naam, byte[]? Inhoud)[] bestanden) : IBestandskeuze
    {
        public IReadOnlyList<IBrowserFile> Bestanden { get; } = [.. bestanden.Select(b => new Bestand(b.Naam, b.Inhoud?.Length ?? 0))];

        /// <summary>Wat het lezen van een bestand gooit (bijv. de browser is weg).</summary>
        public Func<int, Exception?> Fout { get; init; } = _ => null;

        public Task<byte[]?> Lees(int index, long maximum) => Fout(index) is { } fout
            ? Task.FromException<byte[]?>(fout)
            : Task.FromResult(Bestanden[index].Size > maximum ? null : bestanden[index].Inhoud);
    }

    /// <summary>De bestanden die de browser vasthield; lezen lukt hier niet (zoals een lege stroom of een weggehaald bestand).</summary>
    private sealed class Browserbestanden : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            identifier == "los" ? ValueTask.FromResult(default(TValue)!) : ValueTask.FromException<TValue>(new JSException("Niet te lezen."));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>Eén draad met een berichtenlus, zoals het venster van de Windows-app (de dispatcher van de schermen).</summary>
    private sealed class Vensterdraad : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Werk, object? Staat)> rij = [];
        private readonly Thread draad;

        public Vensterdraad()
        {
            draad = new Thread(Draai) { IsBackground = true };
            draad.Start();
        }

        public int Id => draad.ManagedThreadId;

        private void Draai()
        {
            SetSynchronizationContext(this);
            foreach (var (werk, staat) in rij.GetConsumingEnumerable())
            {
                werk(staat);
            }
        }

        public override void Post(SendOrPostCallback d, object? state) => rij.Add((d, state));

        /// <summary>Begint het werk op deze draad, zoals een klik in het venster.</summary>
        public Task Voer(Func<Task> werk)
        {
            var klaar = new TaskCompletionSource();
            Post(async _ =>
            {
                try
                {
                    await werk();
                    klaar.SetResult();
                }
                catch (Exception fout)
                {
                    klaar.SetException(fout);
                }
            }, null);
            return klaar.Task;
        }

        public void Dispose()
        {
            rij.CompleteAdding();
            draad.Join();
            rij.Dispose();
        }
    }
}
