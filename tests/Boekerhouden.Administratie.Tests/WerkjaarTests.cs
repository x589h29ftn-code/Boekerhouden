using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Grootboek;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Pagina's met een jaarkeuze (balans, perioden, kolommenbalans, btw en de rest) openen op het jaar met de laatste
/// boekingen, niet op een leeg nieuw jaar: een administratie die tot vorig jaar is bijgewerkt, opent op vorig jaar. Op een
/// vaste dag (15 oktober 2026).
/// </summary>
public sealed class WerkjaarTests(VasteDagFixture app) : IClassFixture<VasteDagFixture>
{
    [Fact]
    public async Task De_jaarkeuze_opent_op_het_jaar_met_de_laatste_boekingen_tot_en_met_dit_jaar()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Werkjaar B.V.");
        var grootboek = app.Dienst<GrootboekDienst>();

        // Zonder boekingen: dit jaar.
        await Verwacht(grootboek, wie, id, [2026], 2026);

        // Bijgewerkt tot vorig jaar: vorig jaar, en dit jaar staat nog in de keuze.
        await Boek(grootboek, wie, id, "2024-0001", new(2024, 12, 31));
        await Boek(grootboek, wie, id, "2025-0001", new(2025, 6, 30));
        await Verwacht(grootboek, wie, id, [2026, 2025, 2024], 2025);
        Assert.Equal([2026, 2025, 2024], await grootboek.Boekjaren(wie, id));

        // Een vooruit gedateerde boeking verschuift het jaar niet.
        await Boek(grootboek, wie, id, "2027-0001", new(2027, 1, 15));
        await Verwacht(grootboek, wie, id, [2027, 2026, 2025, 2024], 2025);

        // Zodra er dit jaar geboekt is: dit jaar.
        await Boek(grootboek, wie, id, "2026-0001", new(2026, 1, 2));
        Assert.Equal(2026, (await grootboek.Jaren(wie, id)).Werkjaar);

        // Buiten de administratie geen toegang.
        var buitenstaander = await app.Gebruiker("Bart Buiten Werkjaar");
        await Assert.ThrowsAsync<GeenToegangException>(() => grootboek.Jaren(buitenstaander, id));
    }

    [Fact]
    public void Elke_pagina_met_een_jaarkeuze_opent_op_het_werkjaar()
    {
        // Geen pagina neemt meer het eerste (nieuwste) jaar uit de lijst als standaard.
        var paginas = Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages");
        foreach (var pagina in new[]
        {
            "PeriodenPagina", "JaaroverzichtPagina", "ProefbalansPagina", "KolommenbalansPagina", "VpbPagina", "BtwPagina",
            "BtwRondrekeningPagina", "ActivaPagina", "JournaalPagina", "GrootboekkaartPagina", "DagboekenPagina",
            "KostenplaatsPagina", "KostenplaatsenPagina",
        })
        {
            var bron = File.ReadAllText(Path.Combine(paginas, pagina + ".razor"));
            Assert.Contains("await Grootboek.Jaren(g.Wie, Id)", bron, StringComparison.Ordinal);
            Assert.DoesNotContain("jaren[0]", bron, StringComparison.Ordinal);
            Assert.DoesNotContain("boekjaren[0]", bron, StringComparison.Ordinal);
            Assert.DoesNotContain("Boekjaren(g.Wie, Id))[0]", bron, StringComparison.Ordinal);
            Assert.DoesNotContain("FirstOrDefault(vandaag.Year)", bron, StringComparison.Ordinal);
            Assert.DoesNotContain("FirstOrDefault(DateTime.Today.Year)", bron, StringComparison.Ordinal);
        }
    }

    private static async Task Verwacht(GrootboekDienst grootboek, Uitvoerder wie, Guid id, int[] jaren, int werkjaar)
    {
        var keuze = await grootboek.Jaren(wie, id);
        Assert.Equal(jaren, keuze.Jaren);
        Assert.Equal(werkjaar, keuze.Werkjaar);
    }

    private static async Task Boek(GrootboekDienst grootboek, Uitvoerder wie, Guid id, string boekstuk, DateOnly datum) =>
        Assert.True((await grootboek.Boek(wie, id, new Journaalpost("MEM", boekstuk, datum, "Memoriaal " + boekstuk,
            [new Journaalregel("4310", 10m), new Journaalregel("1100", -10m)]))).IsGelukt);
}
