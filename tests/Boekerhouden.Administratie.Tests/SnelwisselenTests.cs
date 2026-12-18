using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Snel van pagina wisselen: een component geeft na de eerste weergave (na een <c>await</c>) een element aan JavaScript,
/// maar dat element kan dan al weg zijn. Het script kreeg <c>null</c> en gooide, en dan stond er een fout in beeld (de
/// proef van de Windows-app vond dat bij het snel wisselen, zie <c>Proef.cs</c>). Elk script dat een element van een
/// component krijgt, kijkt daarom eerst of het er nog is. In de browser: <c>scripts/ui/snelwisselen.js</c>.
/// </summary>
public sealed partial class SnelwisselenTests
{
    public static TheoryData<string, string, string> Koppelingen => new()
    {
        { "sleepvlak.js", "koppel", "vlak" },
        { "sleepvlak.js", "koppelPagina", "vlak" },
        { "sleepvlak.js", "koppelVeld", "vlak" },
        { "factuurontwerp.js", "koppel", "vlak" },
        { "stapel.js", "koppel", "container" },
        { "factuurviewer.js", "bekijk", "container" },
        { "factuurviewer.js", "wijsAan", "container" },
        { "factuurviewer.js", "toon", "container" },
        { "factuurviewer.js", "extern", "container" },
        { "factuurviewer.js", "externLeeg", "container" },
        { "factuurviewer.js", "scheiding", "handvat" },
    };

    [Theory]
    [MemberData(nameof(Koppelingen))]
    public void Een_script_kijkt_eerst_of_het_element_er_nog_is(string script, string functie, string element)
    {
        var bron = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "wwwroot", script));
        var begin = Regex.Match(bron, $@"export (async )?function {functie}\((?<parameters>[^)]*)\)\s*\{{(?<romp>.*?)\n\}}", RegexOptions.Singleline);
        Assert.True(begin.Success, $"{script}: {functie} niet gevonden");
        Assert.StartsWith(element, begin.Groups["parameters"].Value, StringComparison.Ordinal);

        // De eerste opdracht (na commentaar) is de controle.
        var eerste = begin.Groups["romp"].Value.Split('\n').Select(r => r.Trim()).First(r => r.Length > 0 && !r.StartsWith("//", StringComparison.Ordinal));
        Assert.Matches($@"^if \(!{element}\b.*\) return( null)?;$", eerste);
    }

    [Fact]
    public void Het_sleepvlak_laat_een_koppeling_los_die_pas_na_het_opruimen_klaar_is()
    {
        var bron = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Gedeeld", "Sleepvlak.razor"));

        // Het script kan null geven (het vlak is al weg), en is de component intussen opgeruimd, dan meteen weer los.
        Assert.Contains("InvokeAsync<IJSObjectReference?>", bron, StringComparison.Ordinal);
        Assert.Matches(@"if \(opgeruimd\)\s*\{\s*await Los\(gekoppeld\);\s*return;", bron);
        Assert.Matches(@"DisposeAsync\(\)\s*\{\s*opgeruimd = true;", bron);
    }

    private static string Repository()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("De map van de repository is niet gevonden.");
    }
}
