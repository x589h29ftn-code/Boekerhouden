using Boekerhouden.App.Schermen.Gegevens;

namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>Hoe een veegactie heet en eruitziet, in de bank en bij het instellen (Meer, Vegen).</summary>
public static class Veegweergave
{
    /// <summary>Voor de kleur achter de regel (app.css: data-rechts, data-links); leeg = niets.</summary>
    public static string? Code(Veegactie actie) => actie switch
    {
        Veegactie.Prive => "prive",
        Veegactie.FotoMaken => "foto",
        Veegactie.Uploaden => "uploaden",
        _ => null,
    };

    public static string Icoon(Veegactie actie) => actie switch
    {
        Veegactie.Prive => "user",
        Veegactie.FotoMaken => "camera",
        Veegactie.Uploaden => "upload-simple",
        _ => "x",
    };

    /// <summary>Het woord achter de regel tijdens het vegen; bij privé op een betaling die al privé is: "Niet privé".</summary>
    public static string Label(Veegactie actie, bool alPrive = false) => actie switch
    {
        Veegactie.Prive => alPrive ? "Niet privé" : "Privé",
        Veegactie.FotoMaken => "Foto",
        Veegactie.Uploaden => "Uploaden",
        _ => "",
    };

    /// <summary>De naam in de keuzelijst.</summary>
    public static string Keuze(Veegactie actie) => actie switch
    {
        Veegactie.Prive => "Privé",
        Veegactie.FotoMaken => "Foto maken",
        Veegactie.Uploaden => "Uploaden",
        _ => "Niets",
    };
}
