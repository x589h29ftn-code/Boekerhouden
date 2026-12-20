namespace Boekerhouden.App.Schermen.Gegevens;

/// <summary>
/// Wat een rol en de werkwijze van de administratie in de app laten zien (mobiele-app.md §3 en §7a). Dit bepaalt alleen
/// de schermen: Sifer zelf controleert elk recht bij elk verzoek opnieuw (§6), dus een scherm dat er niet zou moeten
/// zijn, krijgt toch geen gegevens.
/// </summary>
public static class Rechten
{
    /// <summary>Overzicht, verkoopfacturen en openstaande posten.</summary>
    public static bool MagCijfers(Klantrol rol) => rol != Klantrol.AlleenAanleveren;

    /// <summary>Bonnen en facturen fotograferen of delen, en bij de bank een bon toevoegen of privé aangeven.</summary>
    public static bool MagScannen(Klantrol rol) => rol != Klantrol.AlleenInzien;

    /// <summary>Het tabblad Bank: alleen bij de werkwijze met bank, en niet voor wie alleen aanlevert (geen cijfers).</summary>
    public static bool ZietBank(AppAdministratie administratie)
    {
        ArgumentNullException.ThrowIfNull(administratie);
        return administratie.Werkwijze == Werkwijze.BankEnBonnen && MagCijfers(administratie.Rol);
    }

    /// <summary>Bij de bank een bon toevoegen of privé aangeven (vegen).</summary>
    public static bool MagBankAanvullen(AppAdministratie administratie)
    {
        ArgumentNullException.ThrowIfNull(administratie);
        return ZietBank(administratie) && MagScannen(administratie.Rol);
    }

    public static string Naam(Klantrol rol) => rol switch
    {
        Klantrol.Ondernemer => "Ondernemer",
        Klantrol.AlleenInzien => "Alleen inzien",
        _ => "Alleen aanleveren",
    };

    public static string Naam(Werkwijze werkwijze) => werkwijze == Werkwijze.BankEnBonnen ? "Bank en bonnen" : "Alleen uploaden";

    /// <summary>Waar de app opent: het overzicht, of zonder cijfers Ingestuurd.</summary>
    public static string Startpagina(Klantrol rol) => MagCijfers(rol) ? "overzicht" : "ingestuurd";
}

/// <summary>Een tabblad onderaan; <paramref name="Hoofd"/> = de ronde knop in het midden (Scannen).</summary>
public sealed record Tabblad(string Naam, string Icoon, string Adres, bool Hoofd = false);

/// <summary>De tabbladen per rol en werkwijze (mobiele-app.md §9).</summary>
public static class Tabbladen
{
    public static readonly Tabblad Overzicht = new("Overzicht", "house", "overzicht");
    public static readonly Tabblad Bank = new("Bank", "bank", "bank");
    public static readonly Tabblad Ingestuurd = new("Ingestuurd", "tray", "ingestuurd");
    public static readonly Tabblad Scannen = new("Scannen", "scan", "scannen", Hoofd: true);
    public static readonly Tabblad Berichten = new("Berichten", "chat-circle-text", "berichten");
    public static readonly Tabblad Meer = new("Meer", "ellipsis", "meer");

    /// <summary>
    /// Met bank: Overzicht, Bank, Scannen, Berichten, Meer (Ingestuurd onder Meer). Alleen uploaden: Ingestuurd in plaats
    /// van Bank. Alleen inzien zonder Scannen, alleen aanleveren zonder Overzicht en Bank.
    /// </summary>
    public static IReadOnlyList<Tabblad> Voor(AppAdministratie administratie)
    {
        ArgumentNullException.ThrowIfNull(administratie);
        var tabs = new List<Tabblad>();
        if (Rechten.MagCijfers(administratie.Rol))
        {
            tabs.Add(Overzicht);
        }

        tabs.Add(Rechten.ZietBank(administratie) ? Bank : Ingestuurd);
        if (Rechten.MagScannen(administratie.Rol))
        {
            tabs.Add(Scannen);
        }

        tabs.Add(Berichten);
        tabs.Add(Meer);
        return tabs;
    }

    /// <summary>
    /// Welk tabblad oplicht bij een adres (zonder de eerste /): een pagina die onder een tabblad valt (een gesprek of een
    /// vraag onder Berichten, verkoopfacturen onder Meer, Ingestuurd onder Meer als er een tabblad Bank is, openstaand
    /// onder Overzicht of, vanuit Meer, onder Meer) laat dat tabblad oplichten.
    /// </summary>
    public static Tabblad? Actief(string pad, IReadOnlyList<Tabblad> tabs)
    {
        ArgumentNullException.ThrowIfNull(pad);
        ArgumentNullException.ThrowIfNull(tabs);
        var eerste = pad.Split('?', '#')[0].Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "overzicht";
        var vanMeer = pad.Contains("van=meer", StringComparison.Ordinal);
        var adres = eerste switch
        {
            "vraag" => pad.Contains("van=ingestuurd", StringComparison.Ordinal) ? (tabs.Contains(Ingestuurd) ? Ingestuurd.Adres : Meer.Adres) : Berichten.Adres,
            "ingestuurd" => tabs.Contains(Ingestuurd) ? Ingestuurd.Adres : Meer.Adres,
            "openstaand" => vanMeer ? Meer.Adres : Overzicht.Adres,
            "verkoopfacturen" or "apparaten" or "instellingen" => Meer.Adres,
            _ => eerste,
        };
        return tabs.FirstOrDefault(t => t.Adres == adres);
    }
}
