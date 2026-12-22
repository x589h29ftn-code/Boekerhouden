using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De bouwstraat en de pakketten (beveiliging §4.10): de CI mag alleen lezen, gebruikt actions op een vaste commit en
/// herstelt pakketten precies volgens de lockbestanden, en pakketten komen alleen van nuget.org.
/// </summary>
public sealed partial class BouwstraatTests
{
    private static readonly string Workflow = File.ReadAllText(Path.Combine(Repository(), ".github", "workflows", "ci.yml"));

    [Fact]
    public void De_bouwstraat_mag_alleen_de_code_lezen()
    {
        Assert.Matches(new Regex(@"(?m)^permissions:\s*\n\s+contents: read\s*$"), Workflow);
        Assert.DoesNotContain("write", Workflow, StringComparison.Ordinal);
        Assert.DoesNotContain("pull_request_target", Workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Elke_action_staat_vast_op_een_commit()
    {
        var acties = Gebruikt().Matches(Workflow).Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(acties);
        Assert.All(acties, a => Assert.Matches(VasteCommit(), a));
    }

    [Fact]
    public void Pakketten_worden_hersteld_volgens_de_lockbestanden()
    {
        Assert.Contains("dotnet restore Boekerhouden.slnx --locked-mode", Workflow, StringComparison.Ordinal);

        var projecten = Directory.EnumerateFiles(Path.Combine(Repository(), "src"), "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(Repository(), "tests"), "*.csproj", SearchOption.AllDirectories));
        Assert.All(projecten, p => Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(p)!, "packages.lock.json")), $"Geen packages.lock.json bij {Path.GetFileName(p)}"));
    }

    /// <summary>
    /// Juist wat naar de gebruiker gaat: ook de Windows-app wordt gemaakt volgens lockbestanden in git, en die
    /// lockbestanden zelf komen niet in de app terecht.
    /// </summary>
    [Fact]
    public void De_Windows_app_wordt_ook_volgens_lockbestanden_gemaakt()
    {
        foreach (var script in new[] { "maak-windows-app.sh", "maak-windows-app.ps1" })
        {
            Assert.Contains("-p:RestoreLockedMode=true", File.ReadAllText(Path.Combine(Repository(), "scripts", script)), StringComparison.Ordinal);
        }

        Assert.Contains("$(MSBuildProjectDirectory)/packages.$(RuntimeIdentifier).lock.json", File.ReadAllText(Path.Combine(Repository(), "Directory.Build.props")), StringComparison.Ordinal);
        Assert.Contains("packages.*.lock.json", File.ReadAllText(Path.Combine(Repository(), "Directory.Build.targets")), StringComparison.Ordinal);
        foreach (var project in new[] { "Administratie.Windows", "Administratie", "Boekhouding", "Documenten", "Domain", "Huisstijl", "Import" })
        {
            Assert.True(File.Exists(Path.Combine(Repository(), "src", $"Boekerhouden.{project}", "packages.win-x64.lock.json")), project);
        }
    }

    [Fact]
    public void Bij_elke_app_hoort_een_lijst_van_onderdelen()
    {
        Assert.Contains("python3 scripts/onderdelenlijst.py publiceer/Sifer-onderdelen.cdx.json", Workflow, StringComparison.Ordinal);

        // Wat niet uit NuGet komt, ziet de lijst niet vanzelf: elke losse bibliotheek staat in het script.
        var script = File.ReadAllText(Path.Combine(Repository(), "scripts", "onderdelenlijst.py"));
        var los = Directory.EnumerateDirectories(Path.Combine(Repository(), "src"))
            .Select(p => Path.Combine(p, "wwwroot", "lib")).Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories).Select(Path.GetFileName).ToList();
        Assert.True(los.Count >= 2);
        Assert.All(los, naam => Assert.Contains($"wwwroot/lib/{naam}", script, StringComparison.Ordinal));
    }

    [Fact]
    public void Pakketten_komen_alleen_van_nuget_org()
    {
        var config = XDocument.Load(Path.Combine(Repository(), "nuget.config")).Root!;
        var bronnen = config.Element("packageSources")!;

        Assert.NotNull(bronnen.Element("clear"));
        var bron = Assert.Single(bronnen.Elements("add"));
        Assert.Equal("https://api.nuget.org/v3/index.json", (string?)bron.Attribute("value"));
        var toewijzing = Assert.Single(config.Element("packageSourceMapping")!.Elements("packageSource"));
        Assert.Equal("*", (string?)Assert.Single(toewijzing.Elements("package")).Attribute("pattern"));
    }

    // "uses: eigenaar/naam@versie" (ook met "- uses:").
    [GeneratedRegex(@"uses:\s*([^\s#]+)")]
    private static partial Regex Gebruikt();

    // eigenaar/naam@ plus de volledige SHA van 40 tekens.
    [GeneratedRegex(@"^[\w.-]+/[\w./-]+@[0-9a-f]{40}$")]
    private static partial Regex VasteCommit();

    private static string Repository()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("Repository niet gevonden.");
    }
}
