using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Documenten;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Het administratiepakket met een tekstherkenning die telt en altijd dezelfde regel in een afbeelding vindt.</summary>
public sealed class BriefpapierFixture : AdministratieFixture
{
    public Logolezer Ocr { get; } = new();

    protected override void Diensten(IServiceCollection diensten)
    {
        foreach (var echt in diensten.Where(d => d.ServiceType == typeof(IOcrMotor)).ToList())
        {
            diensten.Remove(echt);
        }

        diensten.AddSingleton<IOcrMotor>(Ocr);
    }

    public sealed class Logolezer : IOcrMotor
    {
        /// <summary>Wat er in het logo staat; leeg = de tekstherkenning is er (nog) niet.</summary>
        public string? Tekst { get; set; }

        public int Gelezen { get; private set; }

        public Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default)
        {
            Gelezen++;
            return Tekst is null
                ? throw new DocumentException("De tekstherkenning is er niet.")
                : Task.FromResult(new OcrUitkomst(640, 217, [.. Tekst.Split(' ').Select((w, i) => new OcrWoord(w, 20 + (i * 200), 20, 190, 40, 95))]));
        }
    }
}

/// <summary>Een inkoopfactuur (PDF met tekst) waarvan de naam van de leverancier alleen in het logo staat.</summary>
public sealed class InkoopBriefpapierTests(BriefpapierFixture app) : IClassFixture<BriefpapierFixture>
{
    private const string Klant = "Bakkerij Voorbeeld B.V.";

    private static MemoryStream Factuur() => new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fictief", "administratie", "logo-poolster.pdf")));

    private async Task<string?> Tekstlaag(Guid document)
    {
        await using var db = await app.Dienst<IDbContextFactory<AdministratieDbContext>>().CreateDbContextAsync();
        return await db.DocumentInhouden.IgnoreQueryFilters().Where(d => d.DocumentId == document).Select(d => d.Tekstlaag).SingleAsync();
    }

    [Fact]
    public async Task De_leverancier_uit_het_logo_en_het_logo_is_aan_te_wijzen()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie(Klant);
        var inkoop = app.Dienst<InkoopDienst>();
        app.Ocr.Tekst = "Zeilmakerij Poolster";

        var gelezen = await inkoop.Lees(wie, id, Factuur(), "factuur.pdf", "application/pdf");

        var herkend = (await inkoop.Verwerking(wie, id, gelezen.DocumentId!.Value))!.Herkend!;
        Assert.Equal(("Zeilmakerij Poolster", "NL69INGB0123456789", "PS-88", 242m), (herkend.Naam, herkend.Iban, herkend.Factuurnummer, herkend.TotaalInclusief));

        // Het logo staat linksboven op de pagina; de gewone tekst blijft ook aan te wijzen.
        Assert.Equal(["Zeilmakerij Poolster"], await inkoop.TekstInGebied(wie, id, gelezen.DocumentId.Value, 1, 40, 760, 300, 800));
        Assert.Equal([Klant], await inkoop.TekstInGebied(wie, id, gelezen.DocumentId.Value, 1, 50, 635, 300, 652));
        var vreemd = await app.Gebruiker("Vreemd");
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.TekstInGebied(vreemd, id, gelezen.DocumentId.Value, 1, 40, 760, 300, 800));

        // Is de leverancier eenmaal bekend (hier aan het IBAN), dan wordt het logo van de volgende factuur niet meer gelezen.
        var geboekt = await inkoop.Boek(wie, id, gelezen.DocumentId.Value, new(null, new NieuweRelatie(herkend.Naam!, herkend.Iban, null, null), "PS-88",
            new DateOnly(2026, 4, 15), new DateOnly(2026, 4, 29), "Gevelwerk", [new Factuurregel("Gevelwerk", "4310", "I21", 200m, 42m)]));
        Assert.True(geboekt.IsGelukt, string.Join("; ", geboekt.Fouten));
        var eerder = app.Ocr.Gelezen;
        var volgende = await inkoop.Lees(wie, id, new MemoryStream([.. Factuur().ToArray(), (byte)'\n']), "factuur 2.pdf", "application/pdf");
        Assert.Equal(eerder, app.Ocr.Gelezen);
        Assert.Null(await Tekstlaag(volgende.DocumentId!.Value));
    }

    [Fact]
    public async Task Een_eerder_ingelezen_factuur_wordt_bij_opnieuw_herkennen_een_keer_met_het_logo_gelezen()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie(Klant + " 2");
        var inkoop = app.Dienst<InkoopDienst>();
        app.Ocr.Tekst = null;
        var gelezen = (await inkoop.Lees(wie, id, Factuur(), "factuur.pdf", "application/pdf")).DocumentId!.Value;
        Assert.NotEqual("Zeilmakerij Poolster", (await inkoop.Verwerking(wie, id, gelezen))!.Herkend!.Naam);
        Assert.Null(await Tekstlaag(gelezen));

        app.Ocr.Tekst = "Zeilmakerij Poolster";
        await inkoop.VerwerkOpnieuw(wie, id);

        Assert.Equal("Zeilmakerij Poolster", (await inkoop.Verwerking(wie, id, gelezen))!.Herkend!.Naam);
        Assert.Contains("Poolster", await Tekstlaag(gelezen), StringComparison.Ordinal);
        var eerder = app.Ocr.Gelezen;
        await inkoop.VerwerkOpnieuw(wie, id);
        Assert.Equal(eerder, app.Ocr.Gelezen);
        Assert.Equal("Zeilmakerij Poolster", (await inkoop.Verwerking(wie, id, gelezen))!.Herkend!.Naam);
    }

    [Fact]
    public async Task Bij_verkoop_wordt_het_logo_niet_gelezen()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Zeilmakerij Poolster 3");
        app.Ocr.Tekst = "Zeilmakerij Poolster";
        var eerder = app.Ocr.Gelezen;

        var uitkomst = await app.Dienst<VerkoopimportDienst>().Lees(wie, id, Factuur(), "verkoop.pdf", "application/pdf");

        Assert.NotNull(uitkomst.Id);
        Assert.Equal(eerder, app.Ocr.Gelezen);
    }
}
