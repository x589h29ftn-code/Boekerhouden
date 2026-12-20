using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De startpagina (Administraties), Nieuwe administratie en Beheer op een wit vlak, zoals de pagina's in een
/// administratie; de zoekvelden breed genoeg voor hun voorbeeldtekst; de naam op één regel in een kolom die meegeeft;
/// archiveren en verwijderen achter één knop met menu aan het eind van de regel. In de browser:
/// <c>scripts/ui/startpagina.js</c>.
/// </summary>
public sealed class StartpaginaTests
{
    [Fact]
    public void Startpagina_nieuwe_administratie_en_beheer_staan_op_een_wit_vlak()
    {
        Assert.Contains(@"<div class=""startinhoud"">", Bron("Components", "Pages", "Administraties.razor"), StringComparison.Ordinal);
        Assert.Contains(@"<div class=""startinhoud"">", Bron("Components", "Pages", "AdministratieNieuw.razor"), StringComparison.Ordinal);
        Assert.Contains(@"<div class=""beheer-inhoud startinhoud"">", Bron("Components", "Layout", "BeheerLayout.razor"), StringComparison.Ordinal);

        var css = Bron("wwwroot", "vormgeving.css");
        // Hetzelfde vlak als in een administratie, ook op een smal scherm.
        Assert.Equal(2, Regex.Count(css, @"\.administratie-inhoud, \.startinhoud \{"));

        // De regels voor de kop van een pagina (kleine knoppen, vinkjes op één lijn) gelden ook op het witte vlak van de
        // startpagina; niet op .beheer-inhoud, want die class heeft de samenstel-app ook (uitstraling.css is gedeeld).
        var uitstraling = File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Huisstijl", "wwwroot", "uitstraling.css"));
        Assert.DoesNotContain("\n.administratie-inhoud > .d-flex:first-child", uitstraling, StringComparison.Ordinal);
        Assert.DoesNotContain("beheer-inhoud", uitstraling, StringComparison.Ordinal);
        Assert.Equal(7, Regex.Count(uitstraling, Regex.Escape(":is(.administratie-inhoud, .startinhoud) > .d-flex:first-child")));
    }

    [Fact]
    public void De_zoekvelden_zijn_breed_genoeg_voor_hun_voorbeeldtekst()
    {
        var css = Bron("wwwroot", "administratie.css");
        Assert.Matches(@"\n\.zoek-administraties \{\s*width: calc\(30ch \+ 1\.75rem\);\s*\}", css);
        Assert.Matches(@"\n\.zoek-wijzigingslog \{\s*width: calc\(40ch \+ 1\.75rem\);\s*\}", css);

        var start = Bron("Components", "Pages", "Administraties.razor");
        // Niet meer w-auto: dan is het veld zo breed als de browser kiest en kapt de voorbeeldtekst af.
        Assert.Contains(@"<input class=""form-control form-control-sm zoek-administraties"" type=""search"" placeholder=""Zoeken op naam of klantnummer""", start, StringComparison.Ordinal);
        Assert.Contains("zoek-wijzigingslog", Bron("Components", "Pages", "Beheer", "Wijzigingslog.razor"), StringComparison.Ordinal);
    }

    [Fact]
    public void De_naam_geeft_mee_en_de_andere_kolommen_hebben_een_vaste_breedte()
    {
        var pagina = Bron("Components", "Pages", "Administraties.razor");
        Assert.Contains(@"<th class=""rekt"" data-min=""200"">Naam</th>", pagina, StringComparison.Ordinal);
        Assert.Contains(@"<th class=""acties"" data-breedte=""@(MetArchief ? 152 : 44)""></th>", pagina, StringComparison.Ordinal);
        Assert.Contains(@"<td class=""naam""><a href=""/a/@a.Id"" title=""@Tooltip(a)"">@a.Naam</a></td>", pagina, StringComparison.Ordinal);
        Assert.Contains("colspan=\"11\"", pagina, StringComparison.Ordinal);

        var css = Bron("wwwroot", "administratie.css");
        Assert.Contains(".administratielijst { table-layout: fixed; }", css, StringComparison.Ordinal);
        Assert.Contains(".administratielijst td.naam { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }", css, StringComparison.Ordinal);
        // Geen max-width: 0 meer: dat maakte de naam bij het opbouwen piepklein.
        Assert.DoesNotContain("td.naam { max-width: 0", css, StringComparison.Ordinal);
        Assert.DoesNotContain(".administratielijst th.werk {", css, StringComparison.Ordinal);

        // De meegevende kolom wordt niet smaller dan data-min; dan schuift de tabel binnen de kaart.
        var kolommen = Bron("wwwroot", "kolommen.js");
        Assert.Contains("const smalst = Number(koppen[rekt].dataset.min) || 80;", kolommen, StringComparison.Ordinal);
    }

    [Fact]
    public void Archiveren_en_verwijderen_staan_achter_een_knop_met_menu()
    {
        var pagina = Bron("Components", "Pages", "Administraties.razor");
        Assert.DoesNotContain("regelacties", pagina, StringComparison.Ordinal);
        Assert.Contains(@"<span class=""knopmenu regelmenu"" @onkeydown=""SluitMetEscape"">", pagina, StringComparison.Ordinal);
        Assert.Contains(@"aria-haspopup=""menu""", pagina, StringComparison.Ordinal);
        Assert.Contains(@"<Icoon Naam=""ellipsis"" />", pagina, StringComparison.Ordinal);
        Assert.Contains(@"<span class=""menu"" role=""menu"">", pagina, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Count(pagina, @"role=""menuitem"""));

        // De knop pas bij aanwijzen, of zolang het menu open is.
        var css = Bron("wwwroot", "administratie.css");
        Assert.Contains(".administratielijst .regelmenu { margin-left: .5rem; opacity: 0;", css, StringComparison.Ordinal);
        Assert.Contains(".administratielijst .regelmenu:has(> .menu) { opacity: 1; }", css, StringComparison.Ordinal);
    }

    private static string Bron(params string[] delen) =>
        File.ReadAllText(Path.Combine([ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", .. delen]));
}
