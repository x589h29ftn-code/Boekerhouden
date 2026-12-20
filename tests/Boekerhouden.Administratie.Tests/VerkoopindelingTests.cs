using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Een nieuwe verkoopfactuur: de regels hebben de hele breedte nodig, dus op een laptop en in het venster van de
/// Windows-app (1281-1760 breed) staat het voorbeeld naast tekst en knoppen, direct onder de regels, en niet meer
/// onderaan buiten beeld; op een breed scherm naast het hele formulier, zonder gat tussen regels en knoppen.
/// In de browser: <c>scripts/ui/verkoopvoorbeeld.js</c>.
/// </summary>
public sealed class VerkoopindelingTests
{
    [Fact]
    public void Het_formulier_bestaat_uit_kop_en_onder_met_het_voorbeeld_erna()
    {
        var pagina = File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages", "VerkoopfactuurPagina.razor"));
        var kop = pagina.IndexOf("class=\"verkoopformulier verkoop-kop\"", StringComparison.Ordinal);
        var regels = pagina.IndexOf("Aanwijzen=\"Extern\"", StringComparison.Ordinal);
        var onder = pagina.IndexOf("class=\"verkoopformulier verkoop-onder\"", StringComparison.Ordinal);
        var tekst = pagina.IndexOf("id=\"tekst\"", StringComparison.Ordinal);
        var definitief = pagina.IndexOf("@onclick=\"MaakDefinitief\"", Math.Max(onder, 0), StringComparison.Ordinal);
        var voorbeeld = pagina.IndexOf("<aside class=\"verkoop-voorbeeld\"", StringComparison.Ordinal);
        var container = pagina.LastIndexOf("verkoop-maken verkoop-invullen", kop, StringComparison.Ordinal);

        Assert.True(container >= 0 && kop > container, "verkoop-invullen om het formulier");
        Assert.True(kop < regels && regels < onder, "de regels horen bij de kop");
        Assert.True(onder < tekst && tekst < definitief && definitief < voorbeeld, "tekst en knoppen onder, het voorbeeld erna");
    }

    [Fact]
    public void Op_een_laptop_staat_het_voorbeeld_naast_tekst_en_knoppen()
    {
        var css = File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "wwwroot", "administratie.css"));

        // Breed: naast kop en onder, en de tweede rij krijgt wat het voorbeeld langer is (geen gat onder de regels).
        Assert.Matches(@"\.verkoop-invullen \{[^}]*grid-template-rows: auto 1fr;", css);
        Assert.Matches(@"\.verkoop-invullen > \.verkoop-kop ~ aside \{ grid-column: 2; grid-row: 1 / span 2; \}", css);

        // 1281-1760: de kop over de hele breedte, het voorbeeld in de tweede rij naast tekst en knoppen.
        var laptop = Blok(css, "@media (max-width: 1760px)", ".verkoop-invullen");
        Assert.Matches(@"\.verkoop-kop \{ grid-column: 1 / -1; \}", laptop);
        Assert.Matches(@"\.verkoop-kop ~ \.verkoop-voorbeeld \{ grid-row: 2;", laptop);

        // Smaller: alles onder elkaar (anders maakt de grid een tweede kolom bij).
        var smal = Blok(css, "@media (max-width: 1280px)", ".verkoop-invullen");
        Assert.Matches(@"\.verkoop-kop ~ \.verkoop-voorbeeld \{ grid-column: 1; grid-row: 3;", smal);
    }

    /// <summary>De eerste mediaregel met <paramref name="kop"/> die <paramref name="met"/> bevat, tot de sluitende accolade.</summary>
    private static string Blok(string css, string kop, string met)
    {
        foreach (Match m in Regex.Matches(css, Regex.Escape(kop) + @" \{(?<binnen>(?:[^{}]*\{[^}]*\})*[^{}]*)\}"))
        {
            if (m.Groups["binnen"].Value.Contains(met, StringComparison.Ordinal))
            {
                return m.Groups["binnen"].Value;
            }
        }

        throw new Xunit.Sdk.XunitException($"Geen {kop} met {met} in administratie.css.");
    }
}
