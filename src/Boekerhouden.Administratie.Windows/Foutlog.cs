namespace Boekerhouden.Administratie.Windows;

/// <summary>Onverwachte fouten: naar <c>fouten.log</c> in de gegevensmap, en een melding in beeld.</summary>
internal static class Foutlog
{
    public static string Map { get; set; } = Path.GetTempPath();

    /// <summary>Geen melding in beeld (bij de proef: niemand klikt hem weg); alleen het log.</summary>
    public static bool Stil { get; set; }

    public static void Toon(Exception fout, string? melding = null)
    {
        Schrijf(fout);
        if (Stil)
        {
            return;
        }

        MessageBox.Show($"{melding ?? "Er ging iets mis."}{Environment.NewLine}{Environment.NewLine}{fout.Message}{Environment.NewLine}{Environment.NewLine}Details staan in {Path.Combine(Map, "fouten.log")}.",
            "Sifer", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    public static void Schrijf(Exception? fout) => Schrijf(fout?.ToString());

    /// <summary>Een melding zonder uitzondering (bijv. bestanden die de pagina niet aannam).</summary>
    public static void Schrijf(string? melding)
    {
        try
        {
            File.AppendAllText(Path.Combine(Map, "fouten.log"), $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {melding}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Het log is niet te schrijven; de melding in beeld blijft.
        }
    }
}
