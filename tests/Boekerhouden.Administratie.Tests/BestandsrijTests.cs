using Boekerhouden.Administratie.Lokaal;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De rij van bestanden uit Windows (<see cref="Bestandsrij"/>, in het venster van de Windows-app): kort na elkaar in
/// één keer, één levering tegelijk, nog eens als de pagina ze niet aannam, en na twintig seconden opgegeven met een
/// melding in plaats van stil in de rij te blijven staan.
/// </summary>
public sealed class BestandsrijTests
{
    /// <summary>De pagina in het klein: wat ze kreeg, en wat ze (nog) niet aanneemt.</summary>
    private sealed class Pagina
    {
        public List<IReadOnlyList<string>> Leveringen { get; } = [];

        public bool Klaar { get; set; } = true;

        public Func<Task>? Tijdens { get; set; }

        public async Task<IReadOnlyList<string>> Lever(IReadOnlyList<string> bestanden)
        {
            Leveringen.Add(bestanden);
            if (Tijdens is { } tijdens)
            {
                await tijdens();
            }

            return Klaar ? [] : bestanden;
        }
    }

    [Fact]
    public async Task Wat_kort_na_elkaar_binnenkomt_gaat_in_een_keer()
    {
        var rij = new Bestandsrij();
        var pagina = new Pagina();
        rij.Voeg([@"C:\Facturen\a.pdf"]);
        rij.Voeg([@"C:\Facturen\b.pdf", @"C:\Facturen\c.pdf"]);

        var stap = await rij.Lever(pagina.Lever);
        Assert.Equal([@"C:\Facturen\a.pdf", @"C:\Facturen\b.pdf", @"C:\Facturen\c.pdf"], Assert.Single(pagina.Leveringen));
        Assert.Null(stap.Straks);
        Assert.Empty(stap.Opgegeven);
        Assert.Equal(0, rij.Aantal);

        // Niets meer in de rij: de pagina krijgt niets.
        Assert.Null((await rij.Lever(pagina.Lever)).Straks);
        Assert.Single(pagina.Leveringen);
    }

    [Fact]
    public async Task Een_levering_tegelijk_en_wat_intussen_binnenkwam_daarna()
    {
        var rij = new Bestandsrij();
        var pagina = new Pagina();
        Rijstap? tussendoor = null;
        pagina.Tijdens = async () =>
        {
            // Tijdens de levering: een volgend bestand, en het venster probeert het nog eens (de timer).
            rij.Voeg(["d.pdf"]);
            pagina.Tijdens = null;
            tussendoor = await rij.Lever(pagina.Lever);
        };
        rij.Voeg(["a.pdf"]);

        var stap = await rij.Lever(pagina.Lever);
        Assert.Null(tussendoor!.Straks);
        Assert.Empty(tussendoor.Opgegeven);
        Assert.Equal(Bestandsrij.Bundelen, stap.Straks);
        Assert.Equal(["a.pdf"], Assert.Single(pagina.Leveringen));
        Assert.Equal(1, rij.Aantal);

        Assert.Null((await rij.Lever(pagina.Lever)).Straks);
        Assert.Equal(["d.pdf"], pagina.Leveringen[1]);
        Assert.Equal(2, pagina.Leveringen.Count);
    }

    [Fact]
    public async Task Niet_aangenomen_nog_eens_en_na_twintig_seconden_opgegeven_met_een_melding()
    {
        var rij = new Bestandsrij();
        var pagina = new Pagina { Klaar = false };
        rij.Voeg(["a.pdf", "b.pdf"]);
        for (var i = 1; i <= Bestandsrij.HoogstensPogingen; i++)
        {
            var stap = await rij.Lever(pagina.Lever);
            Assert.Equal(Bestandsrij.NogEens, stap.Straks);
            Assert.Empty(stap.Opgegeven);
            Assert.Equal(2, rij.Aantal);
        }

        Assert.Equal(20_000, Bestandsrij.HoogstensPogingen * Bestandsrij.NogEens);
        var opgegeven = await rij.Lever(pagina.Lever);
        Assert.Null(opgegeven.Straks);
        Assert.Equal(["a.pdf", "b.pdf"], opgegeven.Opgegeven);
        Assert.Equal(0, rij.Aantal);
        Assert.Equal(Bestandsrij.HoogstensPogingen + 1, pagina.Leveringen.Count);

        // Daarna komt het niet alsnog binnen; een volgend bestand krijgt weer alle pogingen.
        pagina.Klaar = true;
        Assert.Null((await rij.Lever(pagina.Lever)).Straks);
        rij.Voeg(["c.pdf"]);
        Assert.Null((await rij.Lever(pagina.Lever)).Straks);
        Assert.Equal(["c.pdf"], pagina.Leveringen[^1]);
    }

    [Fact]
    public async Task Een_nieuw_bestand_of_een_nieuwe_pagina_geeft_weer_alle_pogingen()
    {
        var rij = new Bestandsrij();
        var pagina = new Pagina { Klaar = false };
        rij.Voeg(["a.pdf"]);
        for (var i = 1; i < Bestandsrij.HoogstensPogingen; i++)
        {
            await rij.Lever(pagina.Lever);
        }

        rij.Opnieuw();
        for (var i = 1; i < Bestandsrij.HoogstensPogingen; i++)
        {
            Assert.Equal(Bestandsrij.NogEens, (await rij.Lever(pagina.Lever)).Straks);
        }

        rij.Voeg(["b.pdf"]);
        for (var i = 1; i <= Bestandsrij.HoogstensPogingen; i++)
        {
            Assert.Equal(Bestandsrij.NogEens, (await rij.Lever(pagina.Lever)).Straks);
        }

        // De volgorde blijft: wat eerst kwam, gaat eerst.
        Assert.Equal(["a.pdf", "b.pdf"], (await rij.Lever(pagina.Lever)).Opgegeven);
    }

    [Fact]
    public async Task Komt_er_bij_de_laatste_poging_een_bestand_bij_dan_krijgen_ze_samen_weer_alle_pogingen()
    {
        var rij = new Bestandsrij();
        var pagina = new Pagina { Klaar = false };
        rij.Voeg(["a.pdf"]);
        for (var i = 1; i <= Bestandsrij.HoogstensPogingen; i++)
        {
            await rij.Lever(pagina.Lever);
        }

        pagina.Tijdens = () =>
        {
            rij.Voeg(["b.pdf"]);
            return Task.CompletedTask;
        };
        var stap = await rij.Lever(pagina.Lever);
        Assert.Equal(Bestandsrij.NogEens, stap.Straks);
        Assert.Empty(stap.Opgegeven);
        Assert.Equal(2, rij.Aantal);

        pagina.Tijdens = null;
        pagina.Klaar = true;
        Assert.Null((await rij.Lever(pagina.Lever)).Straks);
        Assert.Equal(["a.pdf", "b.pdf"], pagina.Leveringen[^1]);
    }

    [Fact]
    public async Task Een_fout_komt_in_het_log_en_de_bestanden_blijven_in_de_rij()
    {
        var rij = new Bestandsrij();
        var fouten = new List<Exception>();
        rij.Voeg(["a.pdf"]);
        var stap = await rij.Lever(_ => throw new InvalidOperationException("De webweergave is weg."), fouten.Add);
        Assert.Equal(Bestandsrij.NogEens, stap.Straks);
        Assert.Equal("De webweergave is weg.", Assert.Single(fouten).Message);
        Assert.Equal(1, rij.Aantal);

        var pagina = new Pagina();
        Assert.Null((await rij.Lever(pagina.Lever)).Straks);
        Assert.Equal(["a.pdf"], Assert.Single(pagina.Leveringen));
    }

    [Fact]
    public void De_melding_noemt_de_bestanden_en_de_kantoorserver()
    {
        var een = Bestandsrij.Melding([Path.Combine("map", "factuur-1.pdf")]);
        Assert.StartsWith("Dit bestand is niet ingelezen: de pagina kon het niet aannemen.", een, StringComparison.Ordinal);
        Assert.Contains("kantoorserver", een, StringComparison.Ordinal);
        Assert.EndsWith($"{Environment.NewLine}- factuur-1.pdf", een, StringComparison.Ordinal);

        var veel = Bestandsrij.Melding([.. Enumerable.Range(1, 12).Select(i => $"factuur-{i}.pdf")]);
        Assert.StartsWith("Deze bestanden zijn niet ingelezen: de pagina kon ze niet aannemen.", veel, StringComparison.Ordinal);
        Assert.Contains("- factuur-10.pdf", veel, StringComparison.Ordinal);
        Assert.DoesNotContain("factuur-11.pdf", veel, StringComparison.Ordinal);
        Assert.EndsWith("en nog 2", veel, StringComparison.Ordinal);
    }
}
