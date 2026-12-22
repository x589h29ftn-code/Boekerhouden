using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Boekerhouden.Boekhouding.Facturen;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Een begonnen download (<see cref="MeeneemDienst.Begin"/>): de naam, en de zip schrijven. Opruimen geeft de plaats van de gebruiker vrij.</summary>
public sealed class Meeneembestand(string bestandsnaam, Func<Stream, IProgress<Meeneemvoortgang>?, CancellationToken, Task> schrijf, Action klaar) : IDisposable
{
    public string Bestandsnaam { get; } = bestandsnaam;

    /// <summary>Schrijft de zip rechtstreeks naar de stroom; gaat er iets mis, dan is wat er staat geen geldige zip.</summary>
    public Task Schrijf(Stream naar, IProgress<Meeneemvoortgang>? voortgang = null, CancellationToken stoppen = default) => schrijf(naar, voortgang, stoppen);

    public void Dispose() => klaar();
}

/// <summary>Waar het bestand van een factuur of document vandaan komt.</summary>
internal enum Meeneembron
{
    /// <summary>Er is geen bestand (bijv. een openstaande post uit een auditfile, of geweigerd door de virusscan).</summary>
    Geen,

    /// <summary>Een ingelezen document (inkoop).</summary>
    Document,

    /// <summary>Het origineel van een ingelezen verkoopfactuur.</summary>
    Verkoopbestand,

    /// <summary>Een verkoopfactuur die in Sifer gemaakt is: de PDF wordt bij het downloaden gemaakt.</summary>
    Gemaakt,
}

/// <summary>Een regel in de lijst met facturen en documenten, met het bestand in de zip als dat er is.</summary>
internal sealed class Meeneemfactuur
{
    public required string Soort { get; init; }

    public required string Status { get; init; }

    public DateOnly? Datum { get; init; }

    public DateOnly? Vervaldatum { get; init; }

    public string? Relatie { get; init; }

    public string? Naam { get; init; }

    public string? Factuurnummer { get; init; }

    public string? Omschrijving { get; init; }

    public decimal? Bedrag { get; init; }

    public decimal? Openstaand { get; init; }

    public string? Boekstuk { get; init; }

    /// <summary>De naam waarmee het bestand is ingelezen.</summary>
    public string? Origineel { get; init; }

    public Meeneembron Bron { get; init; }

    public Guid Id { get; init; }

    /// <summary>De map als het geen gewone geboekte factuur is; leeg = het jaar.</summary>
    public string? Map { get; init; }

    /// <summary>Waar het bestand in de zip staat.</summary>
    public string? Bestand { get; set; }

    public string? Sha256 { get; set; }

    public string Hoofdmap => $"{(Soort == "Inkoop" ? "Inkoopfacturen" : "Verkoopfacturen")}/{Map ?? Datum?.Year.ToString(CultureInfo.InvariantCulture) ?? "Zonder datum"}";

    /// <summary>Datum, naam en factuurnummer; is dat er niet (nog niet verwerkt), dan de naam van het ingelezen bestand.</summary>
    public string Bestandsnaam(string extensie) => Datum is { } datum && (Naam ?? Factuurnummer) is not null
        ? Documentpad.Bestandsnaam(new Documentgegevens("", Soort, datum, Naam, Factuurnummer, extensie))
        : $"{Path.GetFileNameWithoutExtension(Documentpad.Veilig(Origineel ?? "document"))}{extensie}";
}

/// <summary>Wat er in de zip gekomen is en wat niet lukte; wordt <c>Lees mij.txt</c>.</summary>
internal sealed class Meeneembon(string administratie, DateTimeOffset gemaakt)
{
    public string Administratie { get; } = administratie;

    public DateTimeOffset Gemaakt { get; } = gemaakt;

    public IReadOnlyList<int> Boekjaren { get; set; } = [];

    public int Documenten { get; set; }

    public List<string> Meldingen { get; } = [];

    public string Tekst()
    {
        var tekst = new StringBuilder();
        void Regel(string? regel = null) => tekst.Append(regel).Append("\r\n");

        Regel(Administratie);
        Regel($"Alle gegevens uit Sifer, gemaakt op {Weergave.DatumTijd(Gemaakt)}.");
        Regel();
        Regel($"Boekjaren: {(Boekjaren.Count == 0 ? "geen" : string.Join(", ", Boekjaren))}");
        Regel($"Facturen en documenten: {Documenten}");
        Regel();
        Regel("Wat zit erin");
        Regel("  Inkoopfacturen    de ingelezen facturen en bonnen, per jaar");
        Regel("  Verkoopfacturen   de verkoopfacturen per jaar, met de e-facturen (UBL) in een eigen map");
        Regel("  Stapels           ingelezen stapels zoals ze binnenkwamen (de losse facturen staan ook hierboven)");
        Regel("  Overzichten       lijst van alle facturen, kolommenbalans, grootboekkaarten, openstaande posten, bank (Excel)");
        Regel("  Auditfiles        per boekjaar een auditfile (XAF 3.2): hiermee leest een ander boekhoudpakket de administratie in");
        Regel("  Gegevens          alles wat Sifer bewaart, per soort (JSON), voor wie de gegevens zelf wil verwerken");
        Regel();
        Regel("Niet erin: de schermindeling van gebruikers en wat Sifer leerde van eerdere keuzes. Afschriften bewaart Sifer niet");
        Regel("als bestand; de mutaties staan in Overzichten.");
        Regel();
        Regel("Bewaren: een ondernemer moet zijn administratie 7 jaar bewaren (gegevens over onroerend goed 10 jaar).");
        Regel("Deze map bevat persoonsgegevens en bankrekeningnummers: bewaar hem op een plek waar alleen jij bij kunt.");
        if (Meldingen.Count > 0)
        {
            Regel();
            Regel("Let op");
            foreach (var melding in Meldingen)
            {
                Regel($"  - {melding}");
            }
        }

        return tekst.ToString();
    }
}

/// <summary>
/// Tussen de zip en een webserver, die alleen asynchroon schrijven toelaat. De zip van .NET schrijft bij het sluiten van
/// een bestand het laatste stukje toch synchroon (de stroom van een regel kent geen DisposeAsync); dat blijft hier even
/// in het geheugen staan en gaat mee met wat erna komt. Aan het eind <see cref="FlushAsync"/> aanroepen.
/// </summary>
internal sealed class Zipuitvoer(Stream naar) : Stream
{
    private readonly ArrayBufferWriter<byte> wacht = new();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Write(ReadOnlySpan<byte> buffer) => wacht.Write(buffer);

    public override void Write(byte[] buffer, int offset, int count) => wacht.Write(buffer.AsSpan(offset, count));

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await Leeg(cancellationToken);
        await naar.WriteAsync(buffer, cancellationToken);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush()
    {
        // Pas bij de volgende asynchrone stap.
    }

    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        await Leeg(cancellationToken);
        await naar.FlushAsync(cancellationToken);
    }

    private async ValueTask Leeg(CancellationToken stoppen)
    {
        if (wacht.WrittenCount > 0)
        {
            await naar.WriteAsync(wacht.WrittenMemory, stoppen);
            wacht.ResetWrittenCount();
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}

/// <summary>Zet bestanden in de zip: elk pad één keer, zonder verboden tekens, en overal asynchroon.</summary>
internal sealed class Zipschrijver(ZipArchive zip, TimeProvider tijd)
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    private static readonly JsonWriterOptions Schrijver = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Al gebruikte paden; Windows maakt geen verschil tussen hoofd- en kleine letters.</summary>
    private readonly HashSet<string> paden = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Zet een bestand in de zip en geeft het pad waar het staat: bestaat dat al, dan met een volgnummer.</summary>
    public async Task<string> Voegtoe(string pad, byte[] inhoud, CancellationToken stoppen)
    {
        var (vrij, stroom) = await Open(pad, IsIngepakt(pad) ? CompressionLevel.NoCompression : CompressionLevel.Optimal, stoppen);
        await using (stroom.ConfigureAwait(false))
        {
            await stroom.WriteAsync(inhoud, stoppen);
        }

        return vrij;
    }

    /// <summary>
    /// Een tabel als JSON in <c>Gegevens</c>: per rij de kolommen uit het model. Bestanden (bytes) blijven eruit, die staan
    /// als bestand in de zip.
    /// </summary>
    public async Task Tabel<T>(IEntityType soort, IQueryable<T> rijen, IReadOnlyCollection<string> zonder, CancellationToken stoppen)
        where T : class
    {
        var kolommen = soort.GetProperties().Where(p => p.PropertyInfo is not null && p.ClrType != typeof(byte[]) && !zonder.Contains(p.Name)).Select(p => p.PropertyInfo!).ToList();
        var (_, stroom) = await Open($"Gegevens/{soort.ClrType.Name}.json", CompressionLevel.Optimal, stoppen);
        await using (stroom.ConfigureAwait(false))
        {
            // Eerst in het geheugen: de JSON-schrijver leegt zichzelf na elke waarde, en dat mag naar de browser niet
            // (alleen asynchroon).
            var buffer = new ArrayBufferWriter<byte>();
            var json = new Utf8JsonWriter(buffer, Schrijver);
            await using (json.ConfigureAwait(false))
            {
                json.WriteStartArray();
                await foreach (var rij in rijen.AsAsyncEnumerable().WithCancellation(stoppen))
                {
                    json.WriteStartObject();
                    foreach (var kolom in kolommen)
                    {
                        json.WritePropertyName(kolom.Name);
                        JsonSerializer.Serialize(json, kolom.GetValue(rij), kolom.PropertyType, Json);
                    }

                    json.WriteEndObject();
                    if (buffer.WrittenCount > 64 * 1024)
                    {
                        await stroom.WriteAsync(buffer.WrittenMemory, stoppen);
                        buffer.ResetWrittenCount();
                    }
                }

                json.WriteEndArray();
                await json.FlushAsync(stoppen);
                await stroom.WriteAsync(buffer.WrittenMemory, stoppen);
            }
        }
    }

    private async Task<(string Pad, Stream Stroom)> Open(string pad, CompressionLevel inpakken, CancellationToken stoppen)
    {
        var vrij = Vrij(pad);
        var regel = zip.CreateEntry(vrij, inpakken);
        regel.LastWriteTime = tijd.GetLocalNow();
        return (vrij, await regel.OpenAsync(stoppen));
    }

    /// <summary>Het pad zelf, of met (2), (3) … erachter als er al zo'n bestand in de zip staat.</summary>
    internal string Vrij(string pad)
    {
        // Elk deel apart: een naam uit een factuur kan zo nooit een map maken of buiten de zip wijzen.
        var schoon = string.Join('/', pad.Split('/').Select(Documentpad.Veilig));
        var vrij = schoon;
        for (var n = 2; !paden.Add(vrij); n++)
        {
            var extensie = Path.GetExtension(schoon);
            vrij = $"{schoon[..^extensie.Length]} ({n.ToString(CultureInfo.InvariantCulture)}){extensie}";
        }

        return vrij;
    }

    /// <summary>PDF, foto's en Excel zijn al ingepakt; nog eens inpakken kost alleen tijd.</summary>
    private static bool IsIngepakt(string pad) => Path.GetExtension(pad).ToLowerInvariant() is ".pdf" or ".jpg" or ".jpeg" or ".png" or ".heic" or ".xlsx";
}
