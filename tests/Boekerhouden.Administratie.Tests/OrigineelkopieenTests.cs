using Boekerhouden.Administratie.Lokaal;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De kopieën die de Windows-app maakt om een origineel in het standaardprogramma te openen: één vaste plek per
/// document (niet bij elke klik een nieuwe), alleen PDF of XML, en na een dag weer weg, ook de losse mappen van
/// eerdere versies. Wat niet van ons is, blijft staan.
/// </summary>
public sealed class OrigineelkopieenTests : IDisposable
{
    private readonly string basis = Path.Combine(Path.GetTempPath(), "origineelkopieen-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(basis))
        {
            Directory.Delete(basis, recursive: true);
        }
    }

    [Fact]
    public void Hetzelfde_document_staat_er_een_keer_op_een_vaste_plek()
    {
        var klok = new Klok(DateTimeOffset.UtcNow);
        var kopieen = new Origineelkopieen(basis, klok);
        var document = Guid.NewGuid();
        byte[] pdf = [.. "%PDF-1.4 factuur"u8];

        var pad = kopieen.Schrijf(document, "Factuur 12/3.pdf", ".pdf", pdf);
        Assert.Equal(Path.Combine(basis, "Openen", document.ToString("N"), "Factuur 12 3.pdf"), pad);
        Assert.Equal(pdf, File.ReadAllBytes(pad));

        // Nog eens openen: dezelfde kopie, geen tweede bestand en geen halve schrijfactie ernaast.
        Assert.Equal(pad, kopieen.Schrijf(document, "Factuur 12/3.pdf", ".pdf", pdf));
        Assert.Equal([pad], Directory.GetFiles(Path.Combine(basis, "Openen"), "*", SearchOption.AllDirectories));

        // Een kapotte kopie (bijv. van een afgebroken start) wordt vervangen.
        File.WriteAllBytes(pad, [.. "%PDF-1"u8]);
        Assert.Equal(pad, kopieen.Schrijf(document, "Factuur 12/3.pdf", ".pdf", pdf));
        Assert.Equal(pdf, File.ReadAllBytes(pad));

        // Een ander document krijgt zijn eigen map, ook met dezelfde naam.
        var ander = kopieen.Schrijf(Guid.NewGuid(), "Factuur 12/3.pdf", ".pdf", pdf);
        Assert.NotEqual(Path.GetDirectoryName(pad), Path.GetDirectoryName(ander));

        // Het standaardprogramma start wat er staat: nooit iets anders dan een PDF of XML.
        Assert.Throws<ArgumentException>(() => kopieen.Schrijf(document, "factuur.exe", ".exe", pdf));
        Assert.Throws<ArgumentException>(() => kopieen.Schrijf(document, "factuur", ".pdf\\..\\..\\x.bat", pdf));
    }

    [Fact]
    public void Na_een_dag_ruimt_het_starten_de_kopieen_op_ook_die_van_eerdere_versies()
    {
        var begin = DateTimeOffset.UtcNow;
        var klok = new Klok(begin);
        var kopieen = new Origineelkopieen(basis, klok);
        byte[] pdf = [.. "%PDF-1.4 factuur"u8];
        var a = kopieen.Schrijf(Guid.NewGuid(), "a.pdf", ".pdf", pdf);
        var b = kopieen.Schrijf(Guid.NewGuid(), "b.xml", ".xml", [.. "<Invoice/>"u8]);

        // Een eerdere versie maakte bij elke klik een map met een willekeurige naam; andere bestanden zijn niet van ons.
        var oud = Path.Combine(basis, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(oud);
        File.WriteAllBytes(Path.Combine(oud, "c.pdf"), pdf);
        var anders = Path.Combine(basis, "anders");
        Directory.CreateDirectory(anders);
        File.WriteAllText(Path.Combine(anders, "d.txt"), "blijft");
        File.WriteAllText(Path.Combine(basis, "fouten.log"), "blijft");

        // Vandaag geopend: alles blijft (de gebruiker kan het nog open hebben).
        Assert.Equal(0, kopieen.Ruim());
        Assert.True(File.Exists(a) && File.Exists(b) && Directory.Exists(oud));

        // a wordt de volgende dag nog eens geopend: dan telt de dag opnieuw.
        klok.Nu = begin.AddHours(30);
        Assert.Equal(a, kopieen.Schrijf(Guid.Parse(Path.GetFileName(Path.GetDirectoryName(a))!), "a.pdf", ".pdf", pdf));

        klok.Nu = begin.AddDays(2);
        Assert.Equal(2, kopieen.Ruim());
        Assert.True(File.Exists(a));
        Assert.False(Directory.Exists(Path.GetDirectoryName(b)));
        Assert.False(Directory.Exists(oud));

        klok.Nu = begin.AddDays(3);
        Assert.Equal(1, kopieen.Ruim());
        Assert.False(Directory.Exists(Path.GetDirectoryName(a)));
        Assert.True(File.Exists(Path.Combine(anders, "d.txt")));
        Assert.True(File.Exists(Path.Combine(basis, "fouten.log")));

        // Zonder map (nog nooit iets geopend) is er niets te doen.
        Assert.Equal(0, new Origineelkopieen(Path.Combine(basis, "nergens"), klok).Ruim());
    }

    private sealed class Klok(DateTimeOffset nu) : TimeProvider
    {
        public DateTimeOffset Nu { get; set; } = nu;

        public override DateTimeOffset GetUtcNow() => Nu;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
