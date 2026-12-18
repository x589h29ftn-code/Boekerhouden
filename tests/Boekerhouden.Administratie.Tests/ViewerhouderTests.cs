using Boekerhouden.Administratie.Components.Gedeeld;
using Boekerhouden.Administratie.Lokaal;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De losse factuurviewer van de Windows-app (bijv. op een tweede beeldscherm): één venster, dat bij een volgende
/// factuur blijft staan en alleen van document wisselt (geen nieuw venster met een nieuwe WebView2), en dat weer in
/// beeld komt als het geminimaliseerd of weggeschoven was. Het venster zelf (WinForms) draait alleen op Windows; wat
/// het doet, bepaalt <see cref="Viewerhouder"/>.
/// </summary>
public sealed class ViewerhouderTests
{
    private static readonly Guid Administratie = Guid.NewGuid();

    [Fact]
    public void Een_volgende_factuur_komt_in_hetzelfde_venster()
    {
        var vensters = new List<Nepvenster>();
        var houder = new Viewerhouder((bron, titel) => Nieuw(vensters, bron, titel));
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.False(houder.Open);

        houder.Toon(Administratie, a, "a.pdf", () => { });
        var venster = Assert.Single(vensters);
        Assert.True(houder.Open);
        Assert.Equal(["a.pdf"], venster.Getoond);
        Assert.Equal(a, venster.Bron.Document);

        // De volgende: hetzelfde venster en dezelfde bron, die van document wisselt; het venster komt weer in beeld.
        var gewisseld = 0;
        venster.Bron.Gewisseld += () => gewisseld++;
        houder.Toon(Administratie, b, "b.pdf", () => { });
        Assert.Same(venster, Assert.Single(vensters));
        Assert.Equal((Administratie, b, 1), (venster.Bron.Administratie, venster.Bron.Document, gewisseld));
        Assert.Equal(["a.pdf", "b.pdf"], venster.Getoond);

        // Hetzelfde document nog eens (bijv. Extern op het verwerkscherm): niet opnieuw laden (zoom en scrollplek
        // blijven), wel weer in beeld.
        houder.Toon(Administratie, b, "b.pdf", () => { });
        Assert.Equal(1, gewisseld);
        Assert.Equal(["a.pdf", "b.pdf", "b.pdf"], venster.Getoond);
    }

    [Fact]
    public void Na_sluiten_hoort_het_laatste_verwerkscherm_het_en_komt_er_een_nieuw_venster()
    {
        var vensters = new List<Nepvenster>();
        var houder = new Viewerhouder((bron, titel) => Nieuw(vensters, bron, titel));
        var gehoord = new List<string>();
        houder.Toon(Administratie, Guid.NewGuid(), "a.pdf", () => gehoord.Add("eerste scherm"));
        houder.Toon(Administratie, Guid.NewGuid(), "b.pdf", () => gehoord.Add("tweede scherm"));

        // De gebruiker sluit het venster: alleen het scherm dat er het laatst een document in zette, hoort het.
        vensters[0].Sluit();
        Assert.False(houder.Open);
        Assert.Equal(["tweede scherm"], gehoord);

        // De volgende factuur opent weer een venster, met een eigen bron.
        var c = Guid.NewGuid();
        houder.Toon(Administratie, c, "c.pdf", () => gehoord.Add("derde scherm"));
        Assert.Equal(2, vensters.Count);
        Assert.NotSame(vensters[0].Bron, vensters[1].Bron);
        Assert.Equal(c, vensters[1].Bron.Document);
        Assert.Equal(["c.pdf"], vensters[1].Getoond);
        Assert.True(houder.Open);
    }

    [Fact]
    public void Een_venster_dat_al_dicht_is_wordt_niet_meer_gebruikt()
    {
        var vensters = new List<Nepvenster>();
        var houder = new Viewerhouder((bron, titel) => Nieuw(vensters, bron, titel));
        var gesloten = 0;
        houder.Toon(Administratie, Guid.NewGuid(), "a.pdf", () => gesloten++);

        // Dicht (bijv. al opgeruimd) zonder dat het sluiten nog gemeld is: dan een nieuw venster.
        vensters[0].IsOpen = false;
        Assert.False(houder.Open);
        houder.Toon(Administratie, Guid.NewGuid(), "b.pdf", () => gesloten++);
        Assert.Equal(2, vensters.Count);

        // Meldt het oude venster zich daarna toch nog dicht, dan blijft het nieuwe gewoon in gebruik.
        vensters[0].Sluit();
        Assert.True(houder.Open);
        Assert.Equal(0, gesloten);
        houder.Toon(Administratie, Guid.NewGuid(), "c.pdf", () => gesloten++);
        Assert.Equal(2, vensters.Count);

        vensters[1].Sluit();
        Assert.Equal(1, gesloten);
    }

    [Fact]
    public void De_bron_meldt_alleen_een_ander_document()
    {
        var (a, b, ander) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var bron = new Viewerbron(Administratie, a);
        var gewisseld = new List<Guid>();
        bron.Gewisseld += () => gewisseld.Add(bron.Document);

        Assert.False(bron.Toon(Administratie, a));
        Assert.True(bron.Toon(Administratie, b));
        Assert.True(bron.Toon(ander, b));
        Assert.Equal([b, b], gewisseld);

        // Een trage lading van een vorig document valt af: alleen het huidige telt.
        Assert.True(bron.Is(ander, b));
        Assert.False(bron.Is(Administratie, b));
        Assert.False(bron.Is(ander, a));
    }

    private static Nepvenster Nieuw(List<Nepvenster> vensters, Viewerbron bron, string titel)
    {
        Assert.False(string.IsNullOrEmpty(titel));
        var venster = new Nepvenster(bron);
        vensters.Add(venster);
        return venster;
    }

    private sealed class Nepvenster(Viewerbron bron) : IViewervenster
    {
        public Viewerbron Bron { get; } = bron;

        public List<string> Getoond { get; } = [];

        public bool IsOpen { get; set; } = true;

        public bool Open => IsOpen;

        public event Action? Gesloten;

        public void Toon(string titel) => Getoond.Add(titel);

        public void Sluit()
        {
            IsOpen = false;
            Gesloten?.Invoke();
        }
    }
}
