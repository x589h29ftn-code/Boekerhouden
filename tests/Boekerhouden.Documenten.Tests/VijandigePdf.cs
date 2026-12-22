using System.IO.Compression;
using System.Text;

namespace Boekerhouden.Documenten.Tests;

/// <summary>PDF's zoals een aanvaller ze maakt: klein bestand, veel geheugen of rekentijd.</summary>
internal static class VijandigePdf
{
    /// <summary>Een paar kilobyte die uitgepakt <paramref name="mb"/> MB is (dubbel ingepakt).</summary>
    internal static byte[] Geheugenbom(int mb)
    {
        var blok = new byte[1024 * 1024];
        Array.Fill(blok, (byte)' ');
        return Maak(Pakin(Pakin(Enumerable.Repeat(blok, mb))), "/Filter [/FlateDecode /FlateDecode]");
    }

    /// <summary>Een klein bestand met een paginabeschrijving waar de lezer seconden tot minuten over doet.</summary>
    internal static byte[] Tijdvreter(int herhalingen) =>
        Maak(Pakin(Enumerable.Repeat(Encoding.Latin1.GetBytes(string.Concat(Enumerable.Repeat("BT /F1 12 Tf 50 700 Td (a) Tj ET\n", 30_000))), herhalingen)), "/Filter /FlateDecode");

    private static byte[] Pakin(IEnumerable<byte[]> blokken)
    {
        using var uit = new MemoryStream();
        using (var zlib = new ZLibStream(uit, CompressionLevel.Optimal, leaveOpen: true))
        {
            foreach (var blok in blokken)
            {
                zlib.Write(blok);
            }
        }

        return uit.ToArray();
    }

    private static byte[] Pakin(byte[] inhoud) => Pakin([inhoud]);

    private static byte[] Maak(byte[] pagina, string filter)
    {
        using var uit = new MemoryStream();
        var plekken = new List<long>();
        void Schrijf(string tekst) => uit.Write(Encoding.Latin1.GetBytes(tekst));
        void Object(Action inhoud)
        {
            plekken.Add(uit.Position);
            Schrijf($"{plekken.Count} 0 obj\n");
            inhoud();
            Schrijf("\nendobj\n");
        }

        Schrijf("%PDF-1.4\n");
        Object(() => Schrijf("<< /Type /Catalog /Pages 2 0 R >>"));
        Object(() => Schrijf("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"));
        Object(() => Schrijf("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>"));
        Object(() =>
        {
            Schrijf($"<< /Length {pagina.Length} {filter} >>\nstream\n");
            uit.Write(pagina);
            Schrijf("\nendstream");
        });
        Object(() => Schrijf("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"));
        var tabel = uit.Position;
        Schrijf($"xref\n0 {plekken.Count + 1}\n0000000000 65535 f \n");
        foreach (var plek in plekken)
        {
            Schrijf($"{plek:D10} 00000 n \n");
        }

        Schrijf($"trailer\n<< /Size {plekken.Count + 1} /Root 1 0 R >>\nstartxref\n{tabel}\n%%EOF");
        return uit.ToArray();
    }
}
