using System.Text.Json;
using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Lokaal;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Bestanden uit Windows aan de pagina geven (<see cref="Bestandslevering"/>): in stukken in plaats van één groot script,
/// te groot of onleesbaar met de reden in plaats van stil overgeslagen, en niets kwijt als de pagina er niet klaar voor is.
/// </summary>
public sealed partial class BestandsleveringTests : IDisposable
{
    private readonly string map = Directory.CreateTempSubdirectory("bestandslevering-").FullName;

    public void Dispose() => Directory.Delete(map, recursive: true);

    /// <summary>De pagina in het klein: wat openen.js met de scripts zou doen.</summary>
    private sealed partial class Pagina(bool klaar = true, int deelWeigertNa = int.MaxValue)
    {
        public List<string> Scripts { get; } = [];

        public Dictionary<string, List<byte[]>> Delen { get; } = [];

        public List<JsonElement>? Geopend { get; private set; }

        public Task<string> VoerUit(string script)
        {
            Scripts.Add(script);
            if (script == Bestandslevering.Klaar)
            {
                return Task.FromResult(klaar ? "true" : "false");
            }

            if (Deel().Match(script) is { Success: true } deel)
            {
                if (Delen.Values.Sum(d => d.Count) >= deelWeigertNa)
                {
                    return Task.FromResult("null");
                }

                var sleutel = JsonSerializer.Deserialize<string>(deel.Groups[1].Value)!;
                var inhoud = Convert.FromBase64String(JsonSerializer.Deserialize<string>(deel.Groups[2].Value)!);
                Delen.TryAdd(sleutel, []);
                Delen[sleutel].Add(inhoud);
                return Task.FromResult("true");
            }

            if (Open().Match(script) is { Success: true } open)
            {
                Geopend = JsonSerializer.Deserialize<List<JsonElement>>(open.Groups[1].Value);
                return Task.FromResult("true");
            }

            throw new InvalidOperationException(script);
        }

        public byte[] Inhoud(string sleutel) => [.. Delen[sleutel].SelectMany(d => d)];

        [GeneratedRegex(@"^window\.siferDeel\(("".*?""), ("".*?"")\)$")]
        private static partial Regex Deel();

        [GeneratedRegex(@"^window\.siferOpen\((.*)\)$", RegexOptions.Singleline)]
        private static partial Regex Open();
    }

    private string Bestand(string naam, byte[] inhoud)
    {
        var pad = Path.Combine(map, naam);
        File.WriteAllBytes(pad, inhoud);
        return pad;
    }

    private string Bestand(string naam, long grootte)
    {
        var pad = Path.Combine(map, naam);
        using var stroom = File.Create(pad);
        stroom.SetLength(grootte);
        return pad;
    }

    [Fact]
    public async Task Een_bestand_gaat_in_stukken_naar_de_pagina_en_dan_in_de_lijst()
    {
        var inhoud = Enumerable.Range(0, 10).Select(i => (byte)(i * 25)).ToArray();
        var pad = Bestand("afschrift.sta", inhoud);
        File.SetLastWriteTimeUtc(pad, new DateTime(2026, 3, 31, 12, 0, 0, DateTimeKind.Utc));
        var pagina = new Pagina();

        var over = await Bestandslevering.Lever(pagina.VoerUit, [pad], stuk: 4);

        Assert.Empty(over);
        Assert.Equal(Bestandslevering.Klaar, pagina.Scripts[0]);
        Assert.Equal(3, pagina.Scripts.Count(s => s.StartsWith("window.siferDeel(", StringComparison.Ordinal)));
        Assert.StartsWith("window.siferOpen(", pagina.Scripts[^1], StringComparison.Ordinal);
        var geopend = Assert.Single(pagina.Geopend!);
        Assert.Equal("afschrift.sta", geopend.GetProperty("naam").GetString());
        Assert.Equal(10, geopend.GetProperty("grootte").GetInt64());
        Assert.Equal(new DateTimeOffset(2026, 3, 31, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), geopend.GetProperty("gewijzigd").GetInt64());
        Assert.Equal(inhoud, pagina.Inhoud(geopend.GetProperty("sleutel").GetString()!));
        Assert.False(geopend.TryGetProperty("inhoud", out _));
    }

    [Fact]
    public async Task Een_groot_bestand_wordt_geen_script_van_honderden_mb()
    {
        var pad = Bestand("groot.pdf", InleesDienst.MaximumBytes);
        var pagina = new Pagina();

        Assert.Empty(await Bestandslevering.Lever(pagina.VoerUit, [pad]));

        Assert.All(pagina.Scripts, s => Assert.True(s.Length < 2_200_000, $"een script van {s.Length} tekens"));
        Assert.Equal(InleesDienst.MaximumBytes, pagina.Inhoud(Assert.Single(pagina.Geopend!).GetProperty("sleutel").GetString()!).Length);
    }

    [Fact]
    public async Task Te_groot_of_onleesbaar_wordt_gemeld_niet_stil_overgeslagen()
    {
        var teGroot = Bestand("scan.pdf", InleesDienst.MaximumBytes + 1L);
        var weg = Path.Combine(map, "weg.xml");
        var goed = Bestand("factuur.xml", "<Invoice/>"u8.ToArray());
        var fouten = new List<Exception>();
        var pagina = new Pagina();

        var over = await Bestandslevering.Lever(pagina.VoerUit, [teGroot, weg, goed], fouten.Add);

        Assert.Empty(over);
        var geopend = pagina.Geopend!;
        Assert.Equal(3, geopend.Count);
        Assert.Equal("scan.pdf is groter dan 20 MB en is niet ingelezen.", geopend[0].GetProperty("reden").GetString());
        Assert.Equal(Bestandslevering.TeGroot("scan.pdf", InleesDienst.MaximumBytes), geopend[0].GetProperty("reden").GetString());
        Assert.Equal("weg.xml kon niet worden gelezen en is niet ingelezen; open hem nog eens.", geopend[1].GetProperty("reden").GetString());
        Assert.IsAssignableFrom<IOException>(Assert.Single(fouten));
        Assert.Equal("factuur.xml", geopend[2].GetProperty("naam").GetString());
        Assert.False(geopend[2].TryGetProperty("reden", out _));

        // Van het te grote bestand is niets naar de pagina gegaan.
        Assert.Single(pagina.Delen);
    }

    [Fact]
    public async Task Een_auditfile_mag_zo_groot_zijn_als_bij_nieuwe_administratie()
    {
        Assert.Equal(AuditfileDienst.MaximumBytes, Bestandslevering.Maximum(@"C:\Export\boekjaar.XAF"));
        Assert.Equal(InleesDienst.MaximumBytes, Bestandslevering.Maximum(@"C:\Export\factuur.pdf"));
        Assert.Equal(InleesDienst.MaximumBytes, Bestandslevering.Maximum("afschrift"));

        var pad = Bestand("boekjaar.xaf", InleesDienst.MaximumBytes + 1L);
        var pagina = new Pagina();
        Assert.Empty(await Bestandslevering.Lever(pagina.VoerUit, [pad]));
        var geopend = Assert.Single(pagina.Geopend!);
        Assert.False(geopend.TryGetProperty("reden", out _));
        Assert.Equal(InleesDienst.MaximumBytes + 1L, geopend.GetProperty("grootte").GetInt64());
    }

    [Fact]
    public async Task Een_leeg_bestand_gaat_zonder_stukken()
    {
        var pagina = new Pagina();
        Assert.Empty(await Bestandslevering.Lever(pagina.VoerUit, [Bestand("leeg.pdf", [])]));
        Assert.Equal(0, Assert.Single(pagina.Geopend!).GetProperty("grootte").GetInt64());
        Assert.Empty(pagina.Delen);
    }

    [Fact]
    public async Task Is_de_pagina_er_niet_klaar_voor_dan_blijft_alles_over_voor_later()
    {
        var a = Bestand("a.pdf", [1, 2, 3]);
        var b = Bestand("b.pdf", [4, 5, 6]);

        // Nog geen openen.js (de pagina laadt nog, of een kantoorserver met een oudere versie).
        var nietKlaar = new Pagina(klaar: false);
        Assert.Equal([a, b], await Bestandslevering.Lever(nietKlaar.VoerUit, [a, b]));
        Assert.Single(nietKlaar.Scripts);

        // Halverwege een andere pagina (opnieuw geladen): niets geopend, alles over.
        var weg = new Pagina(deelWeigertNa: 1);
        Assert.Equal([a, b], await Bestandslevering.Lever(weg.VoerUit, [a, b]));
        Assert.Null(weg.Geopend);

        Assert.Empty(await Bestandslevering.Lever(new Pagina().VoerUit, []));
    }

    [Fact]
    public async Task Een_rare_bestandsnaam_breekt_het_script_niet()
    {
        var pagina = new Pagina();
        var pad = Bestand("factuur ('x') & co; é.pdf", [9]);
        Assert.Empty(await Bestandslevering.Lever(pagina.VoerUit, [pad]));
        Assert.Equal("factuur ('x') & co; é.pdf", Assert.Single(pagina.Geopend!).GetProperty("naam").GetString());
    }
}
