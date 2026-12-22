using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Boekerhouden.Administratie.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// De code uit de authenticator-app (TOTP, RFC 6238), maar elke code werkt één keer (beveiliging §4.1). Wie meekijkt of
/// een nagemaakte inlogpagina ertussen zet, kan een net gebruikte code niet nog eens gebruiken. De vorige en de volgende
/// code gelden ook, voor een telefoon waarvan de klok een halve minuut afwijkt; ouder niet.
/// </summary>
public sealed class EenmaligeCode(TimeProvider tijd) : AuthenticatorTokenProvider<Gebruiker>
{
    private const string Aanbieder = "Sifer";
    private const string Naam = "LaatsteCode";
    private const int Seconden = 30;

    public override async Task<bool> ValidateAsync(string purpose, string token, UserManager<Gebruiker> manager, Gebruiker user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);
        if (token is not { Length: 6 } || !token.All(char.IsAsciiDigit)
            || await manager.GetAuthenticatorKeyAsync(user) is not { Length: > 0 } sleutel || Base32(sleutel) is not { Length: > 0 } geheim)
        {
            return false;
        }

        var nu = tijd.GetUtcNow().ToUnixTimeSeconds() / Seconden;
        long? stap = null;
        foreach (var kandidaat in new[] { nu, nu - 1, nu + 1 })
        {
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(geheim, kandidaat)), Encoding.ASCII.GetBytes(token)))
            {
                stap ??= kandidaat;
            }
        }

        if (stap is not { } gevonden
            || (long.TryParse(await manager.GetAuthenticationTokenAsync(user, Aanbieder, Naam), NumberStyles.None, CultureInfo.InvariantCulture, out var laatste) && gevonden <= laatste))
        {
            return false;
        }

        try
        {
            // Twee pogingen tegelijk met dezelfde code: de tweede ziet dat de gebruiker intussen gewijzigd is en faalt.
            return (await manager.SetAuthenticationTokenAsync(user, Aanbieder, Naam, gevonden.ToString(CultureInfo.InvariantCulture))).Succeeded;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    /// <summary>
    /// Vergeet de laatste code: na het instellen van de app, want met de code waarmee je hem aanzette mag je daarna nog
    /// inloggen (instellen is geen inloggen).
    /// </summary>
    public static Task Vergeet(UserManager<Gebruiker> manager, Gebruiker gebruiker)
    {
        ArgumentNullException.ThrowIfNull(manager);
        return manager.RemoveAuthenticationTokenAsync(gebruiker, Aanbieder, Naam);
    }

    private static string Code(byte[] geheim, long stap)
    {
        Span<byte> teller = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(teller, stap);
#pragma warning disable CA5350 // TOTP (RFC 6238) schrijft HMAC-SHA1 voor; zo werken alle authenticator-apps.
        var hash = HMACSHA1.HashData(geheim, teller);
#pragma warning restore CA5350
        var getal = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(hash[^1] & 0x0f, 4)) & 0x7fffffff;
        return (getal % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    private static byte[]? Base32(string tekst)
    {
        var uit = new List<byte>(tekst.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var teken in tekst.TrimEnd('=').ToUpperInvariant())
        {
            var waarde = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(teken, StringComparison.Ordinal);
            if (waarde < 0)
            {
                return null;
            }

            buffer = ((buffer << 5) | waarde) & 0xffff;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                uit.Add((byte)(buffer >> bits));
            }
        }

        return [.. uit];
    }
}
