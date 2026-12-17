using Boekerhouden.Administratie.Lokaal;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Sifer in <i>Openen met</i> (<see cref="Bestandskoppeling"/>): het register alleen schrijven als er iets ontbreekt of
/// anders is, niet bij elke start (dan ververst Verkenner bij elke start alle bestandskoppelingen).
/// </summary>
public sealed class BestandskoppelingTests
{
    private const string Exe = @"C:\Programma's\Sifer\Sifer.exe";

    private static Dictionary<(string, string), object> Register(string exe) =>
        Bestandskoppeling.Gewenst(exe).ToDictionary(w => (w.Sleutel, w.Naam), w => (object?)w.Tekst ?? Array.Empty<byte>());

    private static Func<string, string, object?> Lezer(Dictionary<(string, string), object> register) =>
        (sleutel, naam) => register.GetValueOrDefault((sleutel, naam));

    [Fact]
    public void Alleen_schrijven_als_er_iets_ontbreekt_of_anders_is()
    {
        // De eerste start: er staat nog niets.
        Assert.True(Bestandskoppeling.MoetSchrijven(Exe, (_, _) => null));

        // Alles staat er al: niets schrijven (en Verkenner niet laten verversen).
        var register = Register(Exe);
        Assert.False(Bestandskoppeling.MoetSchrijven(Exe, Lezer(register)));

        // De map van de app is verplaatst: het pad in de opdracht klopt niet meer.
        Assert.True(Bestandskoppeling.MoetSchrijven(@"D:\Sifer\Sifer.exe", Lezer(register)));

        // Eén soort is weg (bijv. door een ander programma opgeruimd).
        register.Remove((@"Software\Classes\.sta\OpenWithProgids", Bestandskoppeling.Programmanaam));
        Assert.True(Bestandskoppeling.MoetSchrijven(Exe, Lezer(register)));
    }

    [Fact]
    public void Sifer_staat_in_openen_met_maar_wordt_nooit_het_standaardprogramma()
    {
        var gewenst = Bestandskoppeling.Gewenst(Exe);
        Assert.Contains(new Registerwaarde(@"Software\Classes\Sifer.Bestand\shell\open\command", "", $"\"{Exe}\" \"%1\""), gewenst);
        Assert.Contains(new Registerwaarde(@"Software\Classes\Sifer.Bestand\DefaultIcon", "", $"\"{Exe}\",0"), gewenst);

        var soorten = gewenst.Where(w => w.Sleutel.EndsWith(@"\OpenWithProgids", StringComparison.Ordinal)).ToList();
        Assert.Equal(Bestandskoppeling.Extensies.Count, soorten.Count);
        Assert.All(soorten, w => Assert.Equal((Bestandskoppeling.Programmanaam, (string?)null), (w.Naam, w.Tekst)));
        Assert.Contains(@"Software\Classes\.xaf\OpenWithProgids", soorten.Select(w => w.Sleutel));

        // Geen standaardwaarde op een soort zelf (bijv. Software\Classes\.pdf): dat zou Sifer het standaardprogramma maken.
        Assert.DoesNotContain(gewenst, w => Bestandskoppeling.Extensies.Any(e => w.Sleutel == $@"Software\Classes\{e}"));
    }
}
