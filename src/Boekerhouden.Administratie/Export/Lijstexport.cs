using System.Globalization;
using ClosedXML.Excel;

namespace Boekerhouden.Administratie.Export;

/// <summary>
/// Een gewone lijst (relaties, bankmutaties, alle facturen) naar Excel: een kop, kolommen met een filter en per cel het
/// juiste type, zodat datums en bedragen te sorteren en op te tellen zijn. Tekst blijft altijd tekst: een naam die met
/// "=" begint, wordt geen formule.
/// </summary>
public static class Lijstexport
{
    private const int Koprij = 4;

    public static byte[] Excel(string titel, string administratie, IReadOnlyList<string> koppen, IEnumerable<object?[]> rijen)
    {
        ArgumentNullException.ThrowIfNull(titel);
        ArgumentNullException.ThrowIfNull(koppen);
        ArgumentNullException.ThrowIfNull(rijen);
        using var boek = new XLWorkbook();
        var blad = boek.AddWorksheet(titel.Length > 31 ? titel[..31] : titel);
        blad.Cell(1, 1).Value = titel;
        blad.Cell(1, 1).Style.Font.Bold = true;
        blad.Cell(1, 1).Style.Font.FontSize = 13;
        blad.Cell(2, 1).Value = administratie;
        blad.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#6c757d");
        for (var k = 0; k < koppen.Count; k++)
        {
            var cel = blad.Cell(Koprij, k + 1);
            cel.Value = koppen[k];
            cel.Style.Font.Bold = true;
            cel.Style.Fill.BackgroundColor = XLColor.FromHtml("#f4f6f8");
        }

        var rij = Koprij + 1;
        foreach (var waarden in rijen)
        {
            for (var k = 0; k < waarden.Length; k++)
            {
                Zet(blad.Cell(rij, k + 1), waarden[k]);
            }

            rij++;
        }

        blad.SheetView.FreezeRows(Koprij);
        blad.Range(Koprij, 1, Math.Max(Koprij, rij - 1), koppen.Count).SetAutoFilter();
        // Alleen de eerste rijen meten: bij tienduizenden mutaties duurt meten langer dan het vullen.
        blad.Columns(1, koppen.Count).AdjustToContents(Koprij, Math.Min(rij, Koprij + 200), 10, 60);
        using var stroom = new MemoryStream();
        boek.SaveAs(stroom);
        return stroom.ToArray();
    }

    private static void Zet(IXLCell cel, object? waarde)
    {
        switch (waarde)
        {
            case null:
                break;
            case DateOnly datum:
                cel.Value = datum.ToDateTime(TimeOnly.MinValue);
                cel.Style.DateFormat.Format = "dd-mm-yyyy";
                break;
            case DateTimeOffset moment:
                cel.Value = moment.LocalDateTime;
                cel.Style.DateFormat.Format = "dd-mm-yyyy hh:mm";
                break;
            case decimal bedrag:
                cel.Value = bedrag;
                cel.Style.NumberFormat.Format = "#,##0.00";
                break;
            case int getal:
                cel.Value = getal;
                break;
            default:
                cel.SetValue(Convert.ToString(waarde, CultureInfo.InvariantCulture) ?? string.Empty);
                break;
        }
    }
}
