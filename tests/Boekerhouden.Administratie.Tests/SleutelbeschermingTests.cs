using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Boekerhouden.Administratie.Identiteit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De sleutels voor cookies en tokens staan nooit leesbaar opgeslagen op een server (beveiliging §4.7): met een
/// certificaat versleuteld, en zonder certificaat start een server buiten Windows niet. De sleutels komen hier in een
/// map in plaats van in de database; de bescherming is dezelfde.
/// </summary>
public sealed class SleutelbeschermingTests : IDisposable
{
    private const string Onversleuteld = "Warning: the key below is in an unencrypted form.";

    private readonly string map = Path.Combine(Path.GetTempPath(), "sleutels-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> providers = [];

    public SleutelbeschermingTests() => Directory.CreateDirectory(map);

    [Fact]
    public void Met_een_certificaat_staan_de_sleutels_versleuteld_en_zijn_ze_terug_te_lezen()
    {
        var pfx = MaakCertificaat("huidig", "geheim-wachtwoord");
        var instellingen = Instellingen(("Sleutels:Certificaat", pfx), ("Sleutels:Wachtwoord", "geheim-wachtwoord"));

        var beschermd = Bescherm(instellingen, ontwikkeling: false).Protect("inlogcookie");

        var sleutel = Assert.Single(Directory.GetFiles(map, "*.xml"));
        var xml = File.ReadAllText(sleutel);
        Assert.Contains("encryptedSecret", xml, StringComparison.Ordinal);
        Assert.DoesNotContain(Onversleuteld, xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<masterKey", xml, StringComparison.Ordinal);

        // Een nieuwe start (andere diensten, hetzelfde certificaat uit het bestand) leest de sleutel en het cookie terug.
        Assert.Equal("inlogcookie", Bescherm(instellingen, ontwikkeling: false).Unprotect(beschermd));
    }

    [Fact]
    public void Na_het_vervangen_van_het_certificaat_lezen_de_oude_sleutels_met_het_oude_certificaat()
    {
        var oud = MaakCertificaat("oud", "oud-wachtwoord");
        var beschermd = Bescherm(Instellingen(("Sleutels:Certificaat", oud), ("Sleutels:Wachtwoord", "oud-wachtwoord")), ontwikkeling: false).Protect("cookie van gisteren");

        var nieuw = MaakCertificaat("nieuw", "nieuw-wachtwoord");
        var instellingen = Instellingen(
            ("Sleutels:Certificaat", nieuw), ("Sleutels:Wachtwoord", "nieuw-wachtwoord"),
            ("Sleutels:OudeCertificaten:0:Pad", oud), ("Sleutels:OudeCertificaten:0:Wachtwoord", "oud-wachtwoord"));

        Assert.Equal("cookie van gisteren", Bescherm(instellingen, ontwikkeling: false).Unprotect(beschermd));
    }

    [Fact]
    public void Zonder_certificaat_start_een_server_buiten_Windows_niet()
    {
        var fout = Assert.Throws<InvalidOperationException>(() => Bescherm(Instellingen(), ontwikkeling: false));
        Assert.Contains("Sleutels:Certificaat", fout.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(map));
    }

    [Fact]
    public void Bij_het_ontwikkelen_mag_het_zonder_certificaat()
    {
        Bescherm(Instellingen(), ontwikkeling: true).Protect("proef");

        Assert.Contains(Onversleuteld, File.ReadAllText(Assert.Single(Directory.GetFiles(map, "*.xml"))), StringComparison.Ordinal);
    }

    [Fact]
    public void Een_sleutel_die_al_onversleuteld_stond_wordt_ingetrokken_zodra_er_een_certificaat_is()
    {
        var oudCookie = Bescherm(Instellingen(), ontwikkeling: true).Protect("cookie met de leesbare sleutel");
        var instellingen = Instellingen(("Sleutels:Certificaat", MaakCertificaat("huidig", "goed")), ("Sleutels:Wachtwoord", "goed"));

        // Het certificaat alleen verandert niets aan de sleutel die er al staat.
        Assert.Equal("cookie met de leesbare sleutel", Bescherm(instellingen, ontwikkeling: false).Unprotect(oudCookie));

        var na = Bescherm(instellingen, ontwikkeling: false);
        Sleutelbescherming.TrekIn(Beheer(), Opgeslagen(), voor: null);

        Assert.Throws<CryptographicException>(() => na.Unprotect(oudCookie));
        var nieuwCookie = na.Protect("nieuw");
        Assert.Equal("nieuw", na.Unprotect(nieuwCookie));
        Assert.Contains(Opgeslagen(), x => x.Contains("encryptedSecret", StringComparison.Ordinal));

        // Nog een keer starten trekt niets meer in.
        var aantal = Opgeslagen().Count;
        Bescherm(instellingen, ontwikkeling: false);
        Sleutelbescherming.TrekIn(Beheer(), Opgeslagen(), voor: null);
        Assert.Equal(aantal, Opgeslagen().Count);
    }

    [Fact]
    public void Na_een_incident_eindigen_alle_sessies_van_voor_het_opgegeven_moment()
    {
        var instellingen = Instellingen(("Sleutels:Certificaat", MaakCertificaat("huidig", "goed")), ("Sleutels:Wachtwoord", "goed"));
        var bescherming = Bescherm(instellingen, ontwikkeling: false);
        var cookie = bescherming.Protect("gestolen");

        // Zoals in de app: intrekken bij het starten, vóór het eerste gebruik (daarna staan de sleutels in het geheugen).
        bescherming = Bescherm(instellingen, ontwikkeling: false);
        Sleutelbescherming.TrekIn(Beheer(), Opgeslagen(), voor: DateTimeOffset.UtcNow.AddDays(-1));
        Assert.Equal("gestolen", bescherming.Unprotect(cookie));

        bescherming = Bescherm(instellingen, ontwikkeling: false);
        Sleutelbescherming.TrekIn(Beheer(), Opgeslagen(), voor: DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Throws<CryptographicException>(() => bescherming.Unprotect(cookie));
    }

    private IKeyManager Beheer() => providers[^1].GetRequiredService<IKeyManager>();

    private List<string> Opgeslagen() => [.. Directory.GetFiles(map, "*.xml").Select(File.ReadAllText)];

    [Fact]
    public void Een_ontbrekend_certificaat_of_een_verkeerd_wachtwoord_geeft_een_duidelijke_melding()
    {
        var weg = Assert.Throws<InvalidOperationException>(() => Bescherm(Instellingen(("Sleutels:Certificaat", Path.Combine(map, "bestaat-niet.pfx"))), ontwikkeling: false));
        Assert.Contains("niet gevonden", weg.Message, StringComparison.Ordinal);

        var pfx = MaakCertificaat("huidig", "goed");
        var verkeerd = Assert.Throws<InvalidOperationException>(() => Bescherm(Instellingen(("Sleutels:Certificaat", pfx), ("Sleutels:Wachtwoord", "fout")), ontwikkeling: false));
        Assert.Contains("wachtwoord", verkeerd.Message, StringComparison.Ordinal);
    }

    /// <summary>De bescherming zoals op een Linux-server (geen DPAPI), met de sleutels in <see cref="map"/>.</summary>
    private IDataProtector Bescherm(IConfiguration instellingen, bool ontwikkeling)
    {
        var services = new ServiceCollection();
        var sleutels = services.AddDataProtection().SetApplicationName("Sleutelproef").PersistKeysToFileSystem(new DirectoryInfo(map));
        Sleutelbescherming.Bescherm(sleutels, instellingen, ontwikkeling, windows: false);
        var provider = services.BuildServiceProvider();
        providers.Add(provider);
        return provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("proef");
    }

    private static IConfiguration Instellingen(params (string Sleutel, string Waarde)[] waarden) =>
        new ConfigurationBuilder().AddInMemoryCollection(waarden.Select(w => new KeyValuePair<string, string?>(w.Sleutel, w.Waarde))).Build();

    private string MaakCertificaat(string naam, string wachtwoord)
    {
        using var rsa = RSA.Create(2048);
        var aanvraag = new CertificateRequest($"CN=Sifer sleutels {naam}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificaat = aanvraag.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(2));
        var pad = Path.Combine(map, naam + ".pfx");
        File.WriteAllBytes(pad, certificaat.Export(X509ContentType.Pfx, wachtwoord));
        return pad;
    }

    public void Dispose()
    {
        foreach (var provider in providers)
        {
            provider.Dispose();
        }

        try
        {
            Directory.Delete(map, recursive: true);
        }
        catch (IOException)
        {
            // Opruimen mag mislukken; het is een tijdelijke map.
        }
    }
}
