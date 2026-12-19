namespace Boekerhouden.App.Tests;

/// <summary>Een klok op 19-12-2026 10:24 (de dag van de verzonnen gegevens) die met de hand verder kan.</summary>
internal sealed class Testklok : TimeProvider
{
    private long tikken;

    public DateTimeOffset Nu { get; set; } = new(2026, 12, 19, 10, 24, 0, TimeSpan.FromHours(1));

    public override DateTimeOffset GetUtcNow() => Nu.ToUniversalTime();

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => tikken;

    /// <summary>Laat de verstreken tijd doorlopen (een zending door de standen), de datum blijft.</summary>
    public void Verder(TimeSpan duur) => tikken += duur.Ticks;
}
