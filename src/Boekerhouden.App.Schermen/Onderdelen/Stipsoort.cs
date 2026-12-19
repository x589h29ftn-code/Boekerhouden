namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>Hoe het ervoor staat, voor het bolletje van een <see cref="Stip"/> (zoals Statusstip in Sifer zelf).</summary>
public enum Stipsoort
{
    /// <summary>Nog te doen of nog niet af (een ring).</summary>
    Open,

    /// <summary>Af: geboekt, betaald (gevuld).</summary>
    Klaar,

    /// <summary>Vraagt aandacht: vervallen, een vraag (de warme kleur).</summary>
    LetOp,

    /// <summary>Bezig: versturen, herkennen (een draaiende ring).</summary>
    Bezig,

    /// <summary>Afgerond en verder niet van belang (lichtgrijs).</summary>
    Uit,
}
