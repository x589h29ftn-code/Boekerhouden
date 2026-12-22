using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Uit welk land een IP-adres komt, om te zien dat iemand ineens ergens anders inlogt (beveiliging §4.1). De lijst zit in
/// de app (<c>landen.gz</c>, gemaakt met <c>scripts/landenlijst.py</c>, publiek domein): er gaat geen adres naar een
/// ander. Het is een aanwijzing en geen bewijs: met een VPN kies je zelf een land. Daarom een signaal, geen slot.
/// </summary>
public static class Landen
{
    private static readonly Lazy<Lijst> Gegevens = new(Lees);

    /// <summary>De landcode (ISO, twee letters), of leeg als het adres onbekend of van een eigen netwerk is.</summary>
    public static string? Van(IPAddress? adres)
    {
        if (adres is null)
        {
            return null;
        }

        var ip = adres.IsIPv4MappedToIPv6 ? adres.MapToIPv4() : adres;
        if (IPAddress.IsLoopback(ip))
        {
            return null;
        }

        var bytes = ip.GetAddressBytes();
        var lijst = Gegevens.Value;
        var land = ip.AddressFamily == AddressFamily.InterNetwork
            ? Zoek(lijst.Begin4, lijst.Land4, BinaryPrimitives.ReadUInt32BigEndian(bytes))
            : Zoek(lijst.Begin6, lijst.Land6, BinaryPrimitives.ReadUInt64BigEndian(bytes));
        return land == 0 ? null : lijst.Codes[land - 1];
    }

    /// <summary>De naam van het land in het Nederlands ("India"), of de code zelf als hij niet in de lijst staat.</summary>
    public static string Naam(string code)
    {
        var lijst = Gegevens.Value;
        var plek = Array.IndexOf(lijst.Codes, code);
        return plek < 0 ? code : lijst.Namen[plek];
    }

    /// <summary>De versie van de lijst (jjjjmmdd in het laatste deel).</summary>
    internal static string Versie => Gegevens.Value.Versie;

    private static int Zoek<T>(T[] begin, byte[] land, T adres)
        where T : IComparable<T>
    {
        var plek = Array.BinarySearch(begin, adres);
        plek = plek >= 0 ? plek : ~plek - 1;
        return plek < 0 ? 0 : land[plek];
    }

    private static Lijst Lees()
    {
        using var bron = typeof(Landen).Assembly.GetManifestResourceStream("Landen")!;
        using var uitgepakt = new MemoryStream();
        using (var gzip = new GZipStream(bron, CompressionMode.Decompress))
        {
            gzip.CopyTo(uitgepakt);
        }

        uitgepakt.Position = 0;
        using var lezer = new BinaryReader(uitgepakt, Encoding.UTF8);
        var versie = Regel(lezer);
        var codes = Regel(lezer).Split(' ');
        var namen = Regel(lezer).Split('\t');
        var begin4 = new uint[lezer.ReadUInt32()];
        for (var i = 0; i < begin4.Length; i++)
        {
            begin4[i] = lezer.ReadUInt32();
        }

        var land4 = lezer.ReadBytes(begin4.Length);
        var begin6 = new ulong[lezer.ReadUInt32()];
        for (var i = 0; i < begin6.Length; i++)
        {
            begin6[i] = lezer.ReadUInt64();
        }

        return new(versie, codes, namen, begin4, land4, begin6, lezer.ReadBytes(begin6.Length));
    }

    private static string Regel(BinaryReader lezer)
    {
        var tekst = new StringBuilder();
        for (var teken = lezer.ReadChar(); teken != '\n'; teken = lezer.ReadChar())
        {
            tekst.Append(teken);
        }

        return tekst.ToString();
    }

    private sealed record Lijst(string Versie, string[] Codes, string[] Namen, uint[] Begin4, byte[] Land4, ulong[] Begin6, byte[] Land6);
}
