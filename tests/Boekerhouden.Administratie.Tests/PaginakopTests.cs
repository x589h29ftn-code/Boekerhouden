using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De regels voor de paginakop (ruimte eronder, alle knoppen en keuzelijsten even hoog en klein, vinkjes op één lijn)
/// gelden ook in een administratie. Daar staat de afdrukkop (alleen op papier) vóór de kop, dus zocht de oude selector
/// (<c>.administratie-inhoud &gt; .d-flex:first-child</c>) daar niets en waren <em>Facturen inlezen</em>, <em>Nieuwe
/// factuur</em>, de jaarkeuze en de knoppengroepen anders hoog dan de rest. In de browser: <c>scripts/ui/consistentie.js</c>
/// (knoppen en velden in de kop even hoog, 46 schermen).
/// </summary>
public sealed class PaginakopTests
{
    /// <summary>De kop: in een administratie de regel direct na de afdrukkop, op de startpagina en bij Beheer de eerste.</summary>
    public const string Kopregel = ":is(.administratie-inhoud > .afdrukkop + .d-flex, .startinhoud > .d-flex:first-child)";

    [Fact]
    public void De_regels_voor_de_paginakop_vinden_de_kop_ook_na_de_afdrukkop()
    {
        var uitstraling = File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Huisstijl", "wwwroot", "uitstraling.css"));
        Assert.Equal(7, Regex.Count(uitstraling, Regex.Escape(Kopregel)));
        Assert.DoesNotContain(".administratie-inhoud > .d-flex:first-child", uitstraling, StringComparison.Ordinal);
        Assert.DoesNotContain(":is(.administratie-inhoud, .startinhoud) > .d-flex:first-child", uitstraling, StringComparison.Ordinal);
        Assert.Contains($"{Kopregel} .btn {{\n    --bs-btn-padding-y: .25rem;", uitstraling.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void In_het_kader_staat_de_kop_direct_na_de_afdrukkop()
    {
        var kader = File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "Components", "Gedeeld", "AdministratieKader.razor"));
        // De afdrukkop heeft geen eigen div erin; direct daarna (alleen witruimte) de kop met de titel.
        Assert.Matches(@"<div class=""administratie-inhoud[^\n]*>\s*(@\*[\s\S]*?\*@\s*)?<div class=""afdrukkop"">(?:(?!<div)[\s\S])*?</div>\s*<div class=""d-flex align-items-center flex-wrap gap-3 mb-3"">", kader);
    }
}
