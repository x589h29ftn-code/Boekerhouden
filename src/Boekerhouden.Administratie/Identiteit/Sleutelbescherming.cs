using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Boekerhouden.Administratie.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Hoe de Data Protection-sleutels van de webapp versleuteld in de database staan (beveiliging §4.7). Met die sleutels
/// worden het inlogcookie, de tokens tegen vervalste formulieren, resetlinks en "dit apparaat onthouden" ondertekend:
/// wie ze kan lezen, kan zich als elke gebruiker voordoen, ook na een patch. Ze staan in dezelfde database als de
/// gegevens, dus wie de tabel leest (een lek, een back-up), mag er niets mee kunnen. Daarom:
/// <list type="bullet">
/// <item>met een certificaat buiten de database als dat is ingesteld (<c>Sleutels:Certificaat</c>, een .pfx-bestand,
/// met <c>Sleutels:Wachtwoord</c> uit de omgeving); na het vervangen van het certificaat leest Sifer oudere sleutels met
/// <c>Sleutels:OudeCertificaten</c>;</item>
/// <item>anders op Windows met de machinesleutel (DPAPI), zoals op de server-pc van kantoor;</item>
/// <item>anders alleen bij het ontwikkelen onversleuteld. Op een server zonder certificaat start de webapp niet
/// (fail closed): beter geen Sifer dan sleutels die iedereen met de database kan gebruiken.</item>
/// </list>
/// </summary>
public static class Sleutelbescherming
{
    public const string Sectie = "Sleutels";

    /// <summary>Zoals de webapp het doet: op Windows met DPAPI als er geen certificaat is.</summary>
    public static void Bescherm(IDataProtectionBuilder sleutels, IConfiguration configuratie, bool ontwikkeling) =>
        Bescherm(sleutels, configuratie, ontwikkeling, OperatingSystem.IsWindows());

    /// <summary>Met <paramref name="windows"/> los van het systeem waarop het draait, voor de tests.</summary>
    internal static void Bescherm(IDataProtectionBuilder sleutels, IConfiguration configuratie, bool ontwikkeling, bool windows)
    {
        ArgumentNullException.ThrowIfNull(sleutels);
        ArgumentNullException.ThrowIfNull(configuratie);

        var pad = configuratie[$"{Sectie}:Certificaat"];
        if (!string.IsNullOrWhiteSpace(pad))
        {
            var huidig = Laad(pad, configuratie[$"{Sectie}:Wachtwoord"], $"{Sectie}:Certificaat");
            var oude = configuratie.GetSection($"{Sectie}:OudeCertificaten").GetChildren()
                .Select((c, i) => Laad(c["Pad"] ?? "", c["Wachtwoord"], $"{Sectie}:OudeCertificaten:{i}:Pad"))
                .ToArray();
            sleutels.ProtectKeysWithCertificate(huidig);
            // Ontsleutelen met het certificaat uit het bestand (niet uit een certificaatopslag van het systeem), en met de
            // oude certificaten voor sleutels van vóór een wissel.
            sleutels.UnprotectKeysWithAnyCertificate([huidig, .. oude]);
            return;
        }

        if (windows && OperatingSystem.IsWindows())
        {
            sleutels.ProtectKeysWithDpapi(protectToLocalMachine: true);
            return;
        }

        if (!ontwikkeling)
        {
            throw new InvalidOperationException(
                $"De sleutels voor cookies en tokens zouden onversleuteld in de database komen. Stel een certificaat in met " +
                $"'{Sectie}:Certificaat' (een .pfx-bestand buiten de database) en '{Sectie}:Wachtwoord' (beveiliging §4.7).");
        }
    }

    /// <summary>
    /// Bij het starten (vóór het eerste gebruik; daarna staan de sleutels in het geheugen): sleutels intrekken die niet
    /// meer te vertrouwen zijn. Een certificaat instellen versleutelt namelijk
    /// alleen nieuwe sleutels; een sleutel die al onversleuteld in de database stond, bleef gewoon in gebruik, en wie een
    /// oude back-up heeft, kan er cookies mee maken. Iedereen logt daarna opnieuw in.
    /// <list type="bullet">
    /// <item>sleutels die onversleuteld zijn opgeslagen, zodra er bescherming is;</item>
    /// <item>alle sleutels van vóór <c>Sleutels:IngetrokkenVoor</c> (een tijdstip), na een incident: zo eindigen alle
    /// sessies in één keer. Alleen het certificaat vervangen doet dat niet.</item>
    /// </list>
    /// </summary>
    public static async Task TrekIn(IServiceProvider services, IConfiguration configuratie)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuratie);
        if (services.GetService<IKeyManager>() is not { } beheer)
        {
            return;
        }

        var beschermd = OperatingSystem.IsWindows() || !string.IsNullOrWhiteSpace(configuratie[$"{Sectie}:Certificaat"]);
        List<string> opgeslagen = [];
        if (beschermd)
        {
            await using var scope = services.CreateAsyncScope();
            opgeslagen = await scope.ServiceProvider.GetRequiredService<AdministratieDbContext>().DataProtectionKeys.AsNoTracking()
                .Where(k => k.Xml != null).Select(k => k.Xml!).ToListAsync();
        }

        DateTimeOffset? voor = null;
        if (configuratie[$"{Sectie}:IngetrokkenVoor"] is { Length: > 0 } tekst)
        {
            voor = DateTimeOffset.TryParse(tekst, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment)
                ? moment
                : throw new InvalidOperationException($"'{Sectie}:IngetrokkenVoor' is geen tijdstip (bijv. 2026-12-21T10:00:00Z): {tekst}");
        }

        // Meestal niets te doen (in de Windows-app staan er geen sleutels in de database): dan de sleutels niet eerst laden.
        if (opgeslagen.Count > 0 || voor is not null)
        {
            TrekIn(beheer, opgeslagen, voor);
        }
    }

    /// <summary>Trekt de onversleutelde sleutels uit <paramref name="opgeslagen"/> in, en alle van vóór <paramref name="voor"/>.</summary>
    internal static void TrekIn(IKeyManager beheer, IEnumerable<string> opgeslagen, DateTimeOffset? voor)
    {
        var geldig = beheer.GetAllKeys().Where(s => !s.IsRevoked).ToDictionary(s => s.KeyId);
        foreach (var xml in opgeslagen.Select(XElement.Parse).Where(x => x.Descendants("masterKey").Any()))
        {
            if (Guid.TryParse((string?)xml.Attribute("id"), out var id) && geldig.Remove(id))
            {
                beheer.RevokeKey(id, "stond onversleuteld opgeslagen");
            }
        }

        if (voor is { } moment && geldig.Values.Any(s => s.CreationDate < moment))
        {
            beheer.RevokeAllKeys(moment, "alle sessies ingetrokken");
        }
    }

    private static X509Certificate2 Laad(string pad, string? wachtwoord, string instelling)
    {
        if (!File.Exists(pad))
        {
            throw new InvalidOperationException($"Het certificaat voor de sleutels ('{instelling}') is niet gevonden: {pad}");
        }

        X509Certificate2 certificaat;
        try
        {
            // Op Linux de privésleutel alleen in het geheugen; op Windows zoals het systeem dat standaard doet.
            certificaat = X509CertificateLoader.LoadPkcs12FromFile(pad, wachtwoord,
                OperatingSystem.IsWindows() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (CryptographicException fout)
        {
            throw new InvalidOperationException($"Het certificaat voor de sleutels ('{instelling}') is niet te openen; klopt het wachtwoord?", fout);
        }

        using var rsa = certificaat.GetRSAPrivateKey();
        if (!certificaat.HasPrivateKey || rsa is null)
        {
            certificaat.Dispose();
            throw new InvalidOperationException($"Het certificaat voor de sleutels ('{instelling}') heeft geen RSA-privésleutel.");
        }

        return certificaat;
    }
}
