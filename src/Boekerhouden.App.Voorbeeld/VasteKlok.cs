namespace Boekerhouden.App.Voorbeeld;

/// <summary>
/// Een klok die altijd op hetzelfde moment staat (de datum en tijd); verstreken tijd (een zending die door de standen
/// loopt) gaat wel gewoon door.
/// </summary>
public sealed class VasteKlok(DateTimeOffset moment) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => moment.ToUniversalTime();

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
}
