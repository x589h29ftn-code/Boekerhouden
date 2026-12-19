using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De factuurviewer bij snel wisselen van document. pdf.js laat de belofte van een document dat tijdens het openen wordt
/// opgeruimd soms nooit afgaan; dan kwam het openen (en het scherm dat erop wachtte) nooit terug. En kwam de koppeling
/// van een viewer pas terug toen het scherm al bij een volgend document was, dan bleef die viewer met zijn worker en
/// luisteraars staan. In de browser, met tellers voor workers, kanalen en luisteraars:
/// <c>scripts/ui/viewerwissel.js</c>.
/// </summary>
public sealed class ViewerwisselTests
{
    private static readonly string[] Toegestaan = ["this.tenzijGestopt", "this.teken"];

    [Fact]
    public void Stoppen_breekt_elk_wachten_tijdens_het_openen_af()
    {
        var bron = Script("factuurviewer.js");
        var laad = Regex.Match(bron, @"\n    async laad\(\) \{(?<romp>.*?)\n    \}\n", RegexOptions.Singleline);
        Assert.True(laad.Success, "laad() niet gevonden");

        // Elk wachten op het document of de bron gaat via tenzijGestopt; alleen het tekenen niet (dat breekt stop zelf af).
        var wachten = Regex.Matches(laad.Groups["romp"].Value, @"await (?<wat>[\w.]+)\(").Select(m => m.Groups["wat"].Value).ToList();
        Assert.NotEmpty(wachten);
        Assert.All(wachten, w => Assert.Contains(w, Toegestaan));
        Assert.Contains("this.tenzijGestopt(this.laden.promise)", bron, StringComparison.Ordinal);
        Assert.Matches(@"stop\(\) \{\s*if \(this\.gestopt\) return;\s*this\.gestopt = true;[^}]*this\.afbreken\(", bron);
    }

    [Fact]
    public void Een_nieuwe_viewer_ruimt_de_vorige_in_hetzelfde_element_op()
    {
        var bron = Script("factuurviewer.js");

        // Als eerste in de constructor, nog voordat het element wordt leeggemaakt.
        Assert.Matches(@"constructor\(container, bron, opties\) \{\s*(//[^\n]*\n\s*)*container\.viewer\?\.stop\(\);\s*container\.viewer = this;", bron);

        // Wat een koppeling erbij zet (kanaal, focusluisteraar), gaat met de viewer mee weg; een oude koppeling doet
        // daarna niets meer met het element.
        foreach (var functie in new[] { "wijsAan", "toon", "extern" })
        {
            Assert.Matches($@"export async function {functie}\((?s:.*?)viewer\.bijStop\(", bron);
        }

        Assert.Matches(@"markeer\(plekken\) \{\s*if \(this\.gestopt\) return;", bron);
        Assert.Matches(@"zetDoel\(naam\) \{\s*if \(this\.gestopt\) return;", bron);
    }

    public static TheoryData<string, string> Schermen => new()
    {
        { Path.Combine("Pages", "FactuurVerwerken.razor"), "toon" },
        { Path.Combine("Gedeeld", "Factuurbeeld.razor"), "bekijk" },
        { Path.Combine("Gedeeld", "Verkooporigineel.razor"), "wijsAan" },
        { Path.Combine("Gedeeld", "Verkooporigineel.razor"), "bekijk" },
    };

    [Theory]
    [MemberData(nameof(Schermen))]
    public void Een_viewer_die_te_laat_terugkomt_gaat_meteen_weer_weg(string scherm, string functie)
    {
        var regels = File.ReadAllLines(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", scherm));
        var aanroep = Array.FindIndex(regels, r => r.Contains($"InvokeAsync<IJSObjectReference?>(\"{functie}\"", StringComparison.Ordinal));
        Assert.True(aanroep >= 0, $"{scherm}: {functie} niet gevonden (of niet met IJSObjectReference?: het script geeft null als het element weg is)");

        // De koppeling komt eerst in een lokale variabele; pas na de controle in het veld.
        var lokaal = Regex.Matches(string.Join('\n', regels[Math.Max(0, aanroep - 2)..(aanroep + 1)]), @"var (?<naam>\w+) = ").LastOrDefault();
        Assert.True(lokaal is not null, $"{scherm}: de koppeling van {functie} gaat niet eerst in een lokale variabele");
        var daarna = string.Join('\n', regels[(aanroep + 1)..Math.Min(regels.Length, aanroep + 10)]);
        Assert.Contains($"await Viewerkoppeling.Sluit({lokaal!.Groups["naam"].Value});", daarna, StringComparison.Ordinal);
    }

    [Fact]
    public void De_losse_viewer_importeert_het_script_een_keer()
    {
        var bron = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Gedeeld", "LosseViewer.razor"));

        // De eerste weergave en een wissel laden tegelijk: beide wachten op dezelfde import.
        Assert.Contains("Task<IJSObjectReference>? module;", bron, StringComparison.Ordinal);
        Assert.Contains("await (module ??= JS.InvokeAsync<IJSObjectReference>(\"import\", \"./factuurviewer.js\").AsTask())", bron, StringComparison.Ordinal);
        Assert.DoesNotContain("module ??= await", bron, StringComparison.Ordinal);
    }

    [Fact]
    public void Kolommen_meten_opnieuw_na_focus_invoer_of_een_vinkje()
    {
        // :focus en :checked veranderen de pagina niet (geen MutationObserver), maar wel wat er in een cel staat.
        var bron = Script("kolommen.js");
        Assert.Matches(@"for \(const soort of \[""focusin"", ""focusout"", ""input"", ""change""\]\) \{\s*document\.addEventListener\(soort, \(\) => stand\+\+, true\);", bron);
    }

    private static string Script(string naam) =>
        File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "wwwroot", naam));

    internal static string Repository()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("De map van de repository is niet gevonden.");
    }
}
