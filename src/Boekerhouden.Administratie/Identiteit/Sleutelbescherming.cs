using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;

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
