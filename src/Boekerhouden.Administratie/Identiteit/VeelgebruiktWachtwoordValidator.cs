using Boekerhouden.Administratie.Data;
using Microsoft.AspNetCore.Identity;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Weigert een wachtwoord dat makkelijk te raden is (beveiliging §4.1). Geen verplichte hoofdletters, cijfers of
/// leestekens: die maken "Welkom2026!" en helpen niet. Wel de lengte, en een schatting van hoeveel pogingen het raden
/// kost, met 30.000 veelgebruikte wachtwoorden uit lekken, namen, woorden, toetsenbordpatronen en jaartallen
/// (<c>zxcvbn</c>, zonder internet), aangevuld met Nederlandse woorden en de naam en het e-mailadres van de gebruiker.
/// </summary>
public sealed class VeelgebruiktWachtwoordValidator : IPasswordValidator<Gebruiker>
{
    public const int Minimum = 12;

    /// <summary>Langer mag niet: het rekenen aan een wachtwoord van megabytes legt de server plat. Een zin past ruim.</summary>
    public const int Maximum = 128;

    /// <summary>De sterkte van 0 tot 4; 4 is meer dan tien miljard pogingen. Met 3 komt "Welkom2026!!" er nog door.</summary>
    private const int Sterkte = 4;

    private static readonly string[] Bekend =
    [
        "wachtwoord", "welkom", "welkom01", "geheim", "boekerhouden", "boekhouden", "boekhouder", "boekhouding", "sifer", "administratie",
        "administrateur", "beheerder", "kantoor", "accountant", "factuur", "zomer", "winter", "lente", "herfst", "voorjaar", "najaar",
        "januari", "februari", "maart", "april", "mei", "juni", "juli", "augustus", "september", "oktober", "november", "december",
        "maandag", "dinsdag", "woensdag", "donderdag", "vrijdag", "zaterdag", "zondag", "nederland", "amsterdam", "rotterdam", "utrecht",
        "groningen", "leeuwarden", "friesland", "ajax", "feyenoord", "heerenveen", "voetbal", "azerty", "vakantie", "hallo", "liefde",
    ];

    public Task<IdentityResult> ValidateAsync(UserManager<Gebruiker> manager, Gebruiker user, string? password)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (string.IsNullOrEmpty(password))
        {
            return Task.FromResult(IdentityResult.Success);
        }

        if (password.Length > Maximum)
        {
            return Task.FromResult(Fout($"Het wachtwoord mag hoogstens {Maximum} tekens zijn."));
        }

        var persoonlijk = Persoonlijk(user);
        if (persoonlijk.Any(w => password.Contains(w, StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult(Fout("Het wachtwoord mag je naam of e-mailadres niet bevatten."));
        }

        // Een korter wachtwoord krijgt al de melding over de lengte (Identity zelf); twee meldingen zijn er een te veel.
        return Task.FromResult(password.Length < Minimum || IsSterk(password, persoonlijk)
            ? IdentityResult.Success
            : Fout("Dit wachtwoord is makkelijk te raden. Neem een paar losse woorden achter elkaar, bijvoorbeeld van dingen die je om je heen ziet."));
    }

    internal static bool IsSterk(string wachtwoord, IEnumerable<string>? persoonlijk = null) =>
        Zxcvbn.Core.EvaluatePassword(wachtwoord, [.. Bekend, .. persoonlijk ?? []]).Score >= Sterkte;

    private static List<string> Persoonlijk(Gebruiker gebruiker)
    {
        var woorden = new List<string>();
        if (gebruiker.Email?.Split('@')[0] is { Length: >= 4 } lokaal)
        {
            woorden.Add(lokaal);
        }

        woorden.AddRange(gebruiker.Naam.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(d => d.Length >= 4));
        return woorden;
    }

    private static IdentityResult Fout(string tekst) =>
        IdentityResult.Failed(new IdentityError { Code = "VeelgebruiktWachtwoord", Description = tekst });
}
