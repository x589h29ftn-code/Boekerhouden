using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Lokaal;
using Boekerhouden.Boekhouding.Activa;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Documenten;
using Boekerhouden.Documenten.Tests;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Een scanner en een lezer die bijhouden welk bestand ze zagen, en in welke volgorde.</summary>
public sealed class EerstScannenFixture : AdministratieFixture
{
    public Wachter Poort { get; } = new();

    protected override void Diensten(IServiceCollection diensten) => diensten.AddSingleton<IVirusscanner>(Poort).AddSingleton<IDocumentlezer>(Poort);

    public sealed class Wachter : IVirusscanner, IDocumentlezer
    {
        private readonly DirecteLezer lezer = new();
        private readonly ConcurrentDictionary<string, bool> schoon = new();

        public Scanuitslag Uitslag { get; set; } = Scanuitslag.Schoon;

        public int Geopend { get; private set; }

        public List<string> Ongescand { get; } = [];

        public void Opnieuw(Scanuitslag uitslag)
        {
            (Uitslag, Geopend) = (uitslag, 0);
            schoon.Clear();
            Ongescand.Clear();
        }

        public Task<Scanresultaat> ScanAsync(Stream inhoud, CancellationToken annulering = default)
        {
            if (Uitslag == Scanuitslag.Schoon)
            {
                schoon[Convert.ToHexString(SHA256.HashData(inhoud))] = true;
            }

            return Task.FromResult(new Scanresultaat(Uitslag, Uitslag == Scanuitslag.Schoon ? null : "proef"));
        }

        private byte[] Open(byte[] inhoud, [System.Runtime.CompilerServices.CallerMemberName] string wat = "")
        {
            Geopend++;
            if (!schoon.ContainsKey(Convert.ToHexString(SHA256.HashData(inhoud))))
            {
                Ongescand.Add(wat);
            }

            return inhoud;
        }

        public bool KanOcr => false;

        public Task<PdfInhoud> Lees(byte[] pdf, CancellationToken annulering = default) => lezer.Lees(Open(pdf), annulering);

        public Task<IReadOnlyList<Tekstwoord>> Woorden(byte[] pdf, CancellationToken annulering = default) => lezer.Woorden(Open(pdf), annulering);

        public Task<IReadOnlyList<Stapelpaginatekst>> Stapelpaginas(byte[] pdf, CancellationToken annulering = default) => lezer.Stapelpaginas(Open(pdf), annulering);

        public Task<IReadOnlyList<byte[]>> Splits(byte[] pdf, IReadOnlyList<IReadOnlyList<int>> groepen, CancellationToken annulering = default) => lezer.Splits(Open(pdf), groepen, annulering);

        public Task<Ocrlaag?> Ocr(byte[] inhoud, CancellationToken annulering = default) => lezer.Ocr(Open(inhoud), annulering);

        public IAsyncEnumerable<Stapelscan> OcrPaginas(byte[] pdf, IReadOnlyList<int> paginas, CancellationToken annulering = default) => lezer.OcrPaginas(Open(pdf), paginas, annulering);

        public Task<Ingelezenstaat> Excelstaat(byte[] xlsx, CancellationToken annulering = default) => lezer.Excelstaat(Open(xlsx), annulering);
    }
}

/// <summary>
/// Besluit B3: geen bestand wordt geopend voordat de virusscanner het schoon vond, langs welke weg het ook binnenkomt. En
/// de app opent zelf niets: dat doet het leesproces (beveiliging §4.15).
/// </summary>
public sealed partial class EerstScannenTests(EerstScannenFixture app) : IClassFixture<EerstScannenFixture>
{
    /// <summary>Elke weg naar binnen, per dienst. Een nieuwe dienst die documenten opent, hoort hierbij.</summary>
    private Dictionary<Type, Func<Uitvoerder, Guid, Task>> Ingangen() => new()
    {
        [typeof(InkoopDienst)] = (wie, id) => app.Dienst<InkoopDienst>().Lees(wie, id, new MemoryStream(FictieveStapel.Pdf()), "factuur.pdf", "application/pdf"),
        [typeof(VerkoopimportDienst)] = (wie, id) => app.Dienst<VerkoopimportDienst>().Lees(wie, id, new MemoryStream(FictieveStapel.Pdf()), "verkoop.pdf", "application/pdf"),
        [typeof(StapelDienst)] = (wie, id) => app.Dienst<StapelDienst>().Lees(wie, id, Factuursoort.Inkoop, new MemoryStream(FictieveStapel.Pdf()), "stapel.pdf"),
        [typeof(InleesDienst)] = (wie, id) => app.Dienst<InleesDienst>().Lees(wie, id, FictiefAfschrift.OktoberPdf(), "los.pdf", "application/pdf"),
        [typeof(BankDienst)] = (wie, id) => app.Dienst<BankDienst>().Lees(wie, id, new MemoryStream(FictiefAfschrift.OktoberPdf()), "afschrift.pdf"),
        [typeof(LoonjournaalDienst)] = (wie, id) => app.Dienst<LoonjournaalDienst>().Lees(wie, id, new MemoryStream(FictiefLoonjournaal.Pdf()), "journaal.pdf"),
        [typeof(BeginbalansDienst)] = (wie, id) => app.Dienst<BeginbalansDienst>().Lees(wie, id, new MemoryStream(FictieveJaarrekening.Pdf()), "jaarrekening.pdf"),
        [typeof(ActivastaatDienst)] = async (wie, id) =>
        {
            var dienst = app.Dienst<ActivastaatDienst>();
            _ = await dienst.Lees(wie, id, new MemoryStream(FictieveJaarrekening.Pdf()), "staat.pdf");
            _ = await dienst.Lees(wie, id, new MemoryStream(ExcelActivastaat.Sjabloon(2025, [("0200", "Inventaris", "Inventaris")])), "staat.xlsx");
        },
    };

    [Theory]
    [InlineData(Scanuitslag.Schoon)]
    [InlineData(Scanuitslag.Besmet)]
    [InlineData(Scanuitslag.NietGescand)]
    public async Task Geen_bestand_open_voor_de_virusscan(Scanuitslag uitslag)
    {
        var wie = await app.Beheerder();
        foreach (var (dienst, lees) in Ingangen())
        {
            var id = await app.Administratie();
            app.Poort.Opnieuw(uitslag);

            await lees(wie, id);

            Assert.True(app.Poort.Ongescand.Count == 0, $"{dienst.Name}: ongescand geopend met {string.Join(", ", app.Poort.Ongescand)}.");
            Assert.True(app.Poort.Geopend > 0 == (uitslag == Scanuitslag.Schoon), $"{dienst.Name}: {app.Poort.Geopend} keer geopend bij {uitslag}.");
        }
    }

    [Fact]
    public void Elke_dienst_die_documenten_opent_staat_in_deze_test()
    {
        var diensten = typeof(InkoopDienst).Assembly.GetTypes()
            .Where(t => t.GetConstructors().Any(c => c.GetParameters().Any(p => p.ParameterType == typeof(IDocumentlezer))))
            .Select(t => t.Name).Order(StringComparer.Ordinal);
        Assert.Equal(Ingangen().Keys.Select(t => t.Name).Order(StringComparer.Ordinal), diensten);
    }

    [Fact]
    public void De_app_opent_zelf_geen_document()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        var bron = Path.Combine(map!.FullName, "src");
        var gevonden = Directory.EnumerateDirectories(bron, "Boekerhouden.Administratie*")
            .SelectMany(p => Directory.EnumerateFiles(p, "*.*", SearchOption.AllDirectories))
            .Where(f => Path.GetExtension(f) is ".cs" or ".razor" && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => Zelfopenen().Matches(File.ReadAllText(f)).Select(m => $"{Path.GetFileName(f)}: {m.Value}"))
            .ToList();
        Assert.Empty(gevonden);
    }

    // Wat een bestand echt opent. PdfBankafschrift, PdfJaarrekening e.d. mogen alleen met woorden (Lees(await lezer.Woorden(…))).
    [GeneratedRegex(@"new DirecteLezer|new OcrLezer|(PdfTekst|ExcelActivastaat|Pdf(Bankafschrift|Jaarrekening|Loonjournaal|Activastaat))\.Lees\((?!await lezer\.)|PdfTekst\.Woorden\(|PdfStapel\.(Paginas|Splits)\(|PdfDocument\.Open|new XLWorkbook\([^)]|SKBitmap\.Decode|SKCodec|PaddleOcr\.Zoek|TesseractOcr\.Zoek")]
    private static partial Regex Zelfopenen();
}

/// <summary>De proef die de CI op Windows in de echte app doet, hier op dit systeem.</summary>
public sealed class LeesproefTests
{
    [Fact]
    public async Task Leest_wat_het_hoort_te_lezen_en_kan_verder_nergens_bij()
    {
        List<string> log = [];
        using var lezer = new Leesproces(Documentlezing.Opties(new Microsoft.Extensions.Configuration.ConfigurationManager()), log.Add);

        var (verslag, fouten) = await Leesproef.Doe(lezer);

        Assert.True(fouten.Count == 0, string.Join('\n', fouten.Concat(verslag).Concat(log)));
        Assert.Empty(log);
        Assert.Contains(verslag, r => r.Contains("foto lezen", StringComparison.Ordinal));
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(7, verslag.Count(r => r.Contains("dicht  ", StringComparison.Ordinal)));
            Assert.DoesNotContain(verslag, r => r.Contains("open   ", StringComparison.Ordinal));
        }
    }
}
