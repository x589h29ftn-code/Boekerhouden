namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De grootboekkaart rustig: dezelfde pijltjes voor vorige/volgende rekening als voor vorige/volgende periode, geen
/// losse terugknop naast het zoekveld (terug gaat met de pijl en de kruimel in de kop, vanuit de kolommenbalans) en de
/// acties in de kop als één groep. In de browser: <c>scripts/ui/grootboekkaart.js</c>.
/// </summary>
public sealed class GrootboekkaartweergaveTests
{
    private const string Pijlknop = @"class=""btn btn-sm btn-link text-secondary px-1""";

    [Fact]
    public void Rekening_en_periode_hebben_dezelfde_pijltjes()
    {
        var pagina = Bron("Components", "Pages", "GrootboekkaartPagina.razor");
        Assert.DoesNotContain("btn-group", pagina, StringComparison.Ordinal);
        Assert.DoesNotContain("btn-outline-secondary", pagina, StringComparison.Ordinal);
        Assert.Contains($@"<button type=""button"" {Pijlknop} title=""Vorige rekening", pagina, StringComparison.Ordinal);
        Assert.Contains($@"<button type=""button"" {Pijlknop} title=""Volgende rekening", pagina, StringComparison.Ordinal);

        var periode = Bron("Components", "Gedeeld", "PeriodeKeuze.razor");
        Assert.Contains($@"<button type=""button"" {Pijlknop} title=""Vorige periode""", periode, StringComparison.Ordinal);
        Assert.Contains($@"<button type=""button"" {Pijlknop} title=""Volgende periode""", periode, StringComparison.Ordinal);

        // Geen eigen maat meer voor de pijltjes bij het bladeren: die maakte ze lager dan die van de periode.
        Assert.DoesNotContain(".bladeren .btn", Bron("wwwroot", "administratie.css"), StringComparison.Ordinal);
    }

    [Fact]
    public void Geen_losse_terugknop_naast_het_zoekveld()
    {
        var pagina = Bron("Components", "Pages", "GrootboekkaartPagina.razor");
        Assert.DoesNotContain("arrow-left", pagina, StringComparison.Ordinal);
        Assert.DoesNotContain("Naar de kolommenbalans", pagina, StringComparison.Ordinal);
        Assert.DoesNotContain("ms-auto kaartzoeken", pagina, StringComparison.Ordinal);
        // Terug gaat met de pijl en de kruimel van de kop, als de pagina met een weg terug is geopend.
        Assert.Contains(@"Terug=""@Terug""", pagina, StringComparison.Ordinal);
        Assert.Contains(@"<a class=""terug"" href=""@terug""", Bron("Components", "Gedeeld", "AdministratieKader.razor"), StringComparison.Ordinal);
    }

    [Fact]
    public void De_acties_in_de_kop_gaan_samen_naar_de_volgende_regel()
    {
        var pagina = Bron("Components", "Pages", "GrootboekkaartPagina.razor");
        var acties = pagina[pagina.IndexOf("<Acties>", StringComparison.Ordinal)..pagina.IndexOf("</Acties>", StringComparison.Ordinal)];
        Assert.StartsWith("<Acties>\n        <div class=\"kaartacties\">", acties.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("rekeningkiezer", acties, StringComparison.Ordinal);
        Assert.Contains("<PeriodeKeuze", acties, StringComparison.Ordinal);
        Assert.Contains("<Downloadmenu", acties, StringComparison.Ordinal);
        Assert.EndsWith("</div>\n    ", acties.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains(".kaartacties {\n    display: flex;\n    flex-wrap: wrap;", Bron("wwwroot", "administratie.css").ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    private static string Bron(params string[] delen) =>
        File.ReadAllText(Path.Combine([ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", .. delen]));
}
