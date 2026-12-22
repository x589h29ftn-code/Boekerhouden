using System.Net;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Waar een sessie vandaan komt: het land en het soort apparaat (beveiliging §4.1). Een lopende sessie die ineens uit een
/// ander land of van een ander soort apparaat komt, is hoogstwaarschijnlijk een gekopieerd cookie: die sessie eindigt
/// (<see cref="Stempelcontrole.Controleer"/>). Een ander adres in hetzelfde land (van wifi naar 4G) is gewoon.
/// </summary>
public sealed record Sessieplek(string? Land, string Apparaat, string? Adres)
{
    public static Sessieplek Van(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var adres = context.Connection.RemoteIpAddress;
        var ip = adres is { IsIPv4MappedToIPv6: true } ? adres.MapToIPv4() : adres;
        return new(Landen.Van(ip), Apparaatnaam(context.Request.Headers.UserAgent.ToString()), ip is null || IPAddress.IsLoopback(ip) ? null : ip.ToString());
    }

    /// <summary>Zoals hij in het cookie staat; alleen het land en het apparaat, niet het adres.</summary>
    public string Kenmerk => $"{Land}|{Apparaat}";

    /// <summary>Is dit een andere plek dan die van het cookie? Een onbekend land telt niet mee.</summary>
    public bool AndersDan(string kenmerk)
    {
        ArgumentNullException.ThrowIfNull(kenmerk);
        var delen = kenmerk.Split('|', 2);
        return delen.Length == 2 && (delen[1] != Apparaat || (delen[0].Length > 0 && Land is not null && delen[0] != Land));
    }

    /// <summary>Browser en systeem in gewone woorden, zonder versie: een update van de browser verandert niets.</summary>
    public static string Apparaatnaam(string? browser)
    {
        browser ??= string.Empty;
        bool Heeft(string tekst) => browser.Contains(tekst, StringComparison.OrdinalIgnoreCase);
        var naam = Heeft("Edg") ? "Edge"
            : Heeft("OPR/") ? "Opera"
            : Heeft("SamsungBrowser") ? "Samsung Internet"
            : Heeft("Firefox") || Heeft("FxiOS") ? "Firefox"
            : Heeft("Chrome") || Heeft("CriOS") ? "Chrome"
            : Heeft("Safari") ? "Safari"
            : "Onbekende browser";
        var systeem = Heeft("iPhone") ? "iPhone"
            : Heeft("iPad") ? "iPad"
            : Heeft("Android") ? "Android"
            : Heeft("Windows") ? "Windows"
            : Heeft("Mac OS") ? "Mac"
            : Heeft("Linux") || Heeft("CrOS") ? "Linux"
            : null;
        return systeem is null ? naam : $"{naam} op {systeem}";
    }
}
