using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Wanneer de gebruiker van deze sessie echt inlogde (met wachtwoord en tweede stap, of een passkey), los van het
/// verversen van het cookie (beveiliging §4.14). Een gestolen cookie of een sessie die al uren openstaat, mag geen
/// inlogmethode toevoegen of verwijderen: daarvoor moet je kort geleden ingelogd zijn (<see cref="Geldig"/>), anders
/// eerst opnieuw inloggen. Het moment staat in de eigenschappen van het cookie (niet in de claims): die blijven bij het
/// verversen (stempelcontrole, <c>RefreshSignInAsync</c>) gelijk en worden alleen bij een nieuwe aanmelding gezet.
/// </summary>
public static class Inlogmoment
{
    public const string Sleutel = ".inlogmoment";

    /// <summary>Hoe lang na het inloggen je inlogmethoden mag wijzigen.</summary>
    public static readonly TimeSpan Geldig = TimeSpan.FromMinutes(10);

    /// <summary>Bij het aanmelden (cookie-event): alleen een nieuwe aanmelding krijgt een moment, verversen houdt het oude.</summary>
    public static Task ZetBijAanmelden(CookieSigningInContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Properties.Items.ContainsKey(Sleutel))
        {
            var nu = (context.HttpContext.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
            context.Properties.Items[Sleutel] = nu.ToString("O", CultureInfo.InvariantCulture);
        }

        return Task.CompletedTask;
    }

    /// <summary>Is de gebruiker van dit verzoek binnen <see cref="Geldig"/> ingelogd?</summary>
    public static async Task<bool> IsRecent(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var resultaat = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var nu = (context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        string? moment = null;
        resultaat.Properties?.Items.TryGetValue(Sleutel, out moment);
        return IsRecent(moment, nu);
    }

    internal static bool IsRecent(string? moment, DateTimeOffset nu) =>
        DateTimeOffset.TryParse(moment, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var ingelogd)
        && ingelogd <= nu.AddMinutes(1) && nu - ingelogd <= Geldig;
}
