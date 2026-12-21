using System.Globalization;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Productie dicht (beveiliging §4.14). Aanvallers scannen het hele internet naar achtergebleven bestanden zoals
/// <c>.git/config</c>, <c>.env</c> of een <c>.bak</c>-kopie: zo'n adres geeft altijd "niet gevonden", nog vóór het
/// inloggen, wat er ook in de map van de app staat. Plus <c>/.well-known/security.txt</c> (RFC 9116): waar iemand een
/// lek kan melden, als dat is ingesteld (<c>Beveiliging:Meldadres</c>, een <c>mailto:</c>- of <c>https:</c>-adres).
/// </summary>
public sealed class Verborgenpaden(RequestDelegate volgende, IConfiguration configuratie, TimeProvider tijd)
{
    public const string SecurityTxt = "/.well-known/security.txt";

    private static readonly string[] Achtergebleven = [".bak", ".old", ".orig", ".swp", ".tmp", ".sql", ".config", ".env", ".log", ".pfx", ".key", ".pem", "~"];

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var pad = context.Request.Path.Value ?? "/";
        if (pad.Equals(SecurityTxt, StringComparison.OrdinalIgnoreCase))
        {
            return Meldadres(context);
        }

        if (IsVerborgen(pad))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return volgende(context);
    }

    /// <summary>
    /// Een map of bestand dat met een punt begint (behalve <c>.well-known</c>), of een achtergebleven kopie. Niet onder
    /// <c>/a/</c>: dat zijn de pagina's van een administratie, met codes en boekstuknummers uit de boekhouding in het
    /// adres (bijv. een relatie "KLANT.OLD"); daar staan nooit bestanden.
    /// </summary>
    public static bool IsVerborgen(string pad)
    {
        ArgumentNullException.ThrowIfNull(pad);
        if (pad.StartsWith("/a/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var delen = pad.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return delen.Any(d => d.StartsWith('.') && !d.Equals(".well-known", StringComparison.OrdinalIgnoreCase))
               || (delen.Length > 0 && Achtergebleven.Any(a => delen[^1].EndsWith(a, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task Meldadres(HttpContext context)
    {
        var adres = configuratie["Beveiliging:Meldadres"];
        if (string.IsNullOrWhiteSpace(adres) || !(adres.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || adres.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // Verloopt over een half jaar (RFC 9116 vraagt minder dan een jaar); zolang Sifer draait, schuift dat mee.
        var verloopt = tijd.GetUtcNow().Date.AddDays(180).ToString("yyyy-MM-dd'T'00:00:00'Z'", CultureInfo.InvariantCulture);
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync($"Contact: {adres.Trim()}\nExpires: {verloopt}\nPreferred-Languages: nl, en\n");
    }
}
