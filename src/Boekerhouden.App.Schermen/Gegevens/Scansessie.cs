namespace Boekerhouden.App.Schermen.Gegevens;

/// <summary>Een hoek van het bijgesneden stuk, als deel van de breedte en hoogte van de foto (0 tot 1).</summary>
public sealed record Hoekpunt(double X, double Y);

/// <summary>Hoe een foto eruit moet zien: zoals een scan, als gewone foto, of zwart-wit.</summary>
public enum Scanfilter
{
    Document,
    Foto,
    ZwartWit,
}

/// <summary>
/// Eén pagina van een zending met de bijsnijding: vier hoeken (linksboven, rechtsboven, rechtsonder, linksonder), een
/// kwartslag draaien (0 tot 3) en een filter. De server snijdt bij en zet recht (Fotoverbetering); het origineel blijft
/// ongewijzigd bewaard (bewaarplicht). Een PDF heeft geen hoeken.
/// </summary>
public sealed record Pagina(Paginabron Bron, string Naam, IReadOnlyList<Hoekpunt>? Hoeken, int Draaiing = 0, Scanfilter Filter = Scanfilter.Document)
{
    /// <summary>De randen die Sifer op de foto vond (in het voorbeeld: de verzonnen bon).</summary>
    public static readonly IReadOnlyList<Hoekpunt> Gevonden = [new(0.257, 0.198), new(0.707, 0.184), new(0.743, 0.802), new(0.293, 0.816)];

    /// <summary>De hele foto.</summary>
    public static readonly IReadOnlyList<Hoekpunt> Heel = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];

    public bool IsFoto => Bron != Paginabron.Bestand;
}

/// <summary>
/// De pagina's die de klant aan het maken is, van camera naar bijsnijden naar versturen, met waar het bij hoort (een vraag
/// of een betaling). Eén per sessie (scoped); begint opnieuw bij een nieuwe scan.
/// </summary>
public sealed class Scansessie
{
    private readonly List<Pagina> paginas = [];

    public IReadOnlyList<Pagina> Paginas => paginas;

    public Guid? Vraag { get; private set; }

    public Guid? Mutatie { get; private set; }

    public Guid? Rekening { get; private set; }

    /// <summary>Begint een nieuwe scan; wat er al was, vervalt.</summary>
    public void Begin(Guid? vraag = null, Guid? mutatie = null, Guid? rekening = null)
    {
        paginas.Clear();
        Vraag = vraag;
        Mutatie = mutatie;
        Rekening = rekening;
    }

    /// <summary>Of de sessie al bij deze vraag of betaling hoort (anders begint een nieuwe).</summary>
    public bool HoortBij(Guid? vraag, Guid? mutatie) => Vraag == vraag && Mutatie == mutatie;

    public int Voegtoe(Pagina pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        if (paginas.Count >= 20)
        {
            throw new InvalidOperationException("Een zending heeft hoogstens 20 pagina's.");
        }

        paginas.Add(pagina);
        return paginas.Count - 1;
    }

    public void Vervang(int index, Pagina pagina) => paginas[index] = pagina;

    public void Verwijder(int index) => paginas.RemoveAt(index);
}
