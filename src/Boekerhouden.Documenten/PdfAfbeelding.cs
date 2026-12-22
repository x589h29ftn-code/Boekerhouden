using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Filters;

namespace Boekerhouden.Documenten;

/// <summary>Een afbeelding uit een PDF als gewoon bestand (JPEG of PNG).</summary>
internal static class PdfAfbeelding
{
    /// <summary>De afbeelding als JPEG of PNG, of leeg als het een soort is die niet te lezen is.</summary>
    public static byte[]? Bestand(IPdfImage beeld) => Jpeg(beeld) ?? (beeld.TryGetPng(out var png) ? png : null);

    /// <summary>
    /// De JPEG zoals hij in de PDF zit, of leeg als het er geen is. Sommige pakketten pakken de JPEG nog eens in (als
    /// tekst of gecomprimeerd); die laag gaat er dan eerst af.
    /// </summary>
    private static byte[]? Jpeg(IPdfImage beeld)
    {
        if (OcrLezer.Afbeeldingssoort(beeld.RawBytes) == "jpeg")
        {
            return beeld.RawBytes.ToArray();
        }

        var filters = DefaultFilterProvider.Instance.GetFilters(beeld.ImageDictionary);
        if (filters.Count < 2 || filters[^1] is not DctDecodeFilter)
        {
            return null;
        }

        Memory<byte> inhoud = beeld.RawBytes.ToArray();
        for (var i = 0; i < filters.Count - 1; i++)
        {
            inhoud = filters[i].Decode(inhoud, beeld.ImageDictionary, DefaultFilterProvider.Instance, i);
        }

        return OcrLezer.Afbeeldingssoort(inhoud.Span) == "jpeg" ? inhoud.ToArray() : null;
    }
}
