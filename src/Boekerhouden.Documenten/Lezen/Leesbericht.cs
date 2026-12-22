using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Boekerhouden.Documenten;

/// <summary>Wat het leesproces moet doen; de namen horen bij <see cref="IDocumentlezer"/>.</summary>
internal enum Leesvraag
{
    Lees,
    Woorden,
    Stapelpaginas,
    Splits,
    Ocr,
    OcrPaginas,
    Excelstaat,

    /// <summary>Proberen wat een overgenomen leesproces zou willen (<see cref="Leesproces.Proef"/>).</summary>
    Proef,
}

/// <summary>De vraag aan het leesproces; het document zelf gaat als los stuk mee.</summary>
/// <param name="Geheugen">Hoeveel geheugen (bytes) het lezen hoogstens mag gebruiken.</param>
internal sealed record Leesopdracht(Leesvraag Vraag, long Geheugen, IReadOnlyList<IReadOnlyList<int>>? Groepen = null, IReadOnlyList<int>? Paginas = null, Proefdoel? Doel = null);

/// <summary>Waar de proef bij probeert te komen.</summary>
/// <param name="Bestand">Een bestand dat het leesproces niet hoort te kunnen lezen, bijv. de instellingen van de app.</param>
/// <param name="Poort">Een poort op deze machine waar iets luistert.</param>
/// <param name="Proces">Een ander proces van dezelfde gebruiker: de app zelf.</param>
public sealed record Proefdoel(string Bestand, int Poort, int Proces);

/// <summary>Eén poging van de proef: is het dicht, of lukte het?</summary>
public sealed record Proefregel(Proefsoort Soort, string Wat, bool Dicht);

/// <summary>Wat een overgenomen leesproces zou willen.</summary>
public enum Proefsoort
{
    BestandLezen,
    MapBekijken,
    BestandSchrijven,
    Verbinden,
    ProgrammaStarten,
    AnderProces,
}

/// <summary>Wat er terugkomt uit het leesproces.</summary>
internal enum Berichtsoort : byte
{
    /// <summary>De opdracht van de app.</summary>
    Opdracht = 1,

    /// <summary>Het leesproces staat klaar (<see cref="Afscherming"/>).</summary>
    Klaar = 2,

    /// <summary>Eén gelezen pagina van een stapel.</summary>
    Pagina = 3,

    /// <summary>De uitkomst; daarna stopt het proces.</summary>
    Uitkomst = 4,

    /// <summary>Het bestand is niet te lezen (<see cref="Leesfout"/>); daarna stopt het proces.</summary>
    Fout = 5,
}

/// <param name="ZonderMotor">De tekstherkenning kon niet starten: dit ligt niet aan het bestand.</param>
internal sealed record Leesfout(string Melding, bool ZonderMotor = false);

/// <summary>Wat het leesproces niet meer kan, zoals het dat zelf heeft vastgesteld bij het starten.</summary>
/// <param name="Wijzigen">Het kan geen bestanden van de gebruiker of van de app schrijven of wijzigen.</param>
/// <param name="Lezen">Het kan geen bestanden lezen, behalve de eigen programmabestanden en de bibliotheken van het systeem.</param>
/// <param name="Netwerk">Het kan geen verbinding maken.</param>
/// <param name="Programmas">Het kan geen ander programma starten (behalve de tekstherkenning, als die een los programma is).</param>
/// <param name="Geheugen">Het geheugen is begrensd door het systeem.</param>
public sealed record Afscherming(bool Wijzigen, bool Lezen, bool Netwerk, bool Programmas, bool Geheugen)
{
    public static Afscherming Geen { get; } = new(false, false, false, false, false);

    public bool Volledig => Wijzigen && Lezen && Netwerk && Programmas && Geheugen;

    /// <summary>
    /// Is alles dicht wat op dit systeem dicht hoort te zijn? Op Windows blijven lezen en verbinding maken open
    /// (beveiliging §4.15); dat is bekend en geen melding waard bij elke start.
    /// </summary>
    public bool Zoalsverwacht => Volledig || (OperatingSystem.IsWindows() && Wijzigen && Programmas && Geheugen);

    public override string ToString()
    {
        static string Ja(bool waarde) => waarde ? "ja" : "nee";
        return $"wijzigen {Ja(Wijzigen)}, lezen {Ja(Lezen)}, netwerk {Ja(Netwerk)}, programma's {Ja(Programmas)}, geheugen {Ja(Geheugen)}";
    }
}

/// <summary>
/// Eén bericht tussen de app en het leesproces, over stdin en stdout: de soort, een stuk JSON en losse stukken inhoud.
/// De app vertrouwt het leesproces niet: elke lengte heeft een grens, en het geheugen groeit pas met wat er echt komt.
/// </summary>
internal static class Leesbericht
{
    /// <summary>
    /// Berekende eigenschappen gaan niet mee, een plek op een pagina kan in een vreemde PDF oneindig zijn, en een
    /// verplicht veld dat ontbreekt of leeg is, is een fout.
    /// </summary>
    internal static readonly JsonSerializerOptions Json = new()
    {
        IgnoreReadOnlyProperties = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    internal static async Task Schrijf<T>(Stream stroom, Berichtsoort soort, T waarde, IReadOnlyList<byte[]>? stukken = null, CancellationToken annulering = default)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(waarde, Json);
        var kop = new byte[9];
        kop[0] = (byte)soort;
        BinaryPrimitives.WriteInt32LittleEndian(kop.AsSpan(1), json.Length);
        BinaryPrimitives.WriteInt32LittleEndian(kop.AsSpan(5), stukken?.Count ?? 0);
        await stroom.WriteAsync(kop, annulering).ConfigureAwait(false);
        await stroom.WriteAsync(json, annulering).ConfigureAwait(false);
        foreach (var stuk in stukken ?? [])
        {
            var lengte = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(lengte, stuk.Length);
            await stroom.WriteAsync(lengte, annulering).ConfigureAwait(false);
            await stroom.WriteAsync(stuk, annulering).ConfigureAwait(false);
        }

        await stroom.FlushAsync(annulering).ConfigureAwait(false);
    }

    /// <summary>Het volgende bericht, of leeg als de andere kant gestopt is.</summary>
    /// <exception cref="InvalidDataException">Het bericht klopt niet of is groter dan mag.</exception>
    internal static async Task<Ontvangen?> Lees(Stream stroom, long maximumJson, long maximumStukken, CancellationToken annulering = default)
    {
        var kop = new byte[9];
        var gelezen = await stroom.ReadAtLeastAsync(kop, kop.Length, throwOnEndOfStream: false, annulering).ConfigureAwait(false);
        if (gelezen == 0)
        {
            return null;
        }

        if (gelezen < kop.Length)
        {
            throw new InvalidDataException("Het bericht is afgebroken.");
        }

        var json = BinaryPrimitives.ReadInt32LittleEndian(kop.AsSpan(1));
        var aantal = BinaryPrimitives.ReadInt32LittleEndian(kop.AsSpan(5));
        if (!Enum.IsDefined((Berichtsoort)kop[0]) || json < 0 || json > maximumJson || aantal < 0 || aantal > PdfStapel.MaximumPaginas)
        {
            throw new InvalidDataException("Het bericht klopt niet of is te groot.");
        }

        var inhoud = await Stuk(stroom, json, annulering).ConfigureAwait(false);
        var stukken = new List<byte[]>();
        var totaal = 0L;
        var lengte = new byte[4];
        for (var i = 0; i < aantal; i++)
        {
            await stroom.ReadExactlyAsync(lengte, annulering).ConfigureAwait(false);
            var grootte = BinaryPrimitives.ReadInt32LittleEndian(lengte);
            totaal += grootte;
            if (grootte < 0 || totaal > maximumStukken)
            {
                throw new InvalidDataException("Het bericht is te groot.");
            }

            stukken.Add(await Stuk(stroom, grootte, annulering).ConfigureAwait(false));
        }

        return new Ontvangen((Berichtsoort)kop[0], inhoud, stukken);
    }

    /// <summary>Leest een stuk; wie een grote lengte noemt maar niets stuurt, kost geen geheugen.</summary>
    private static async Task<byte[]> Stuk(Stream stroom, int lengte, CancellationToken annulering)
    {
        const int Stap = 1024 * 1024;
        var buffer = new byte[Math.Min(lengte, Stap)];
        var gelezen = 0;
        while (true)
        {
            await stroom.ReadExactlyAsync(buffer.AsMemory(gelezen), annulering).ConfigureAwait(false);
            gelezen = buffer.Length;
            if (gelezen == lengte)
            {
                return buffer;
            }

            Array.Resize(ref buffer, (int)Math.Min(lengte, 2L * gelezen));
        }
    }
}

/// <summary>Een ontvangen bericht, nog niet uitgepakt.</summary>
internal sealed record Ontvangen(Berichtsoort Soort, byte[] Inhoud, IReadOnlyList<byte[]> Stukken)
{
    /// <exception cref="InvalidDataException">De inhoud is niet wat er verwacht werd.</exception>
    internal T? Als<T>()
    {
        try
        {
            return JsonSerializer.Deserialize<T>(Inhoud, Leesbericht.Json);
        }
        catch (Exception fout) when (fout is JsonException or ArgumentException or NotSupportedException or OverflowException)
        {
            throw new InvalidDataException("Het bericht klopt niet.", fout);
        }
    }
}
