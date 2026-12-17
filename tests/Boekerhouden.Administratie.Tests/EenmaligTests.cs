using System.Collections.Concurrent;
using System.Diagnostics;
using Boekerhouden.Administratie.Lokaal;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Eén Sifer tegelijk (de Windows-app): een volgende start geeft zijn bestanden door, ook terwijl de eerste nog
/// opstart; opnieuw starten wacht op de vorige in plaats van te verdwijnen. Elke "start" draait op een eigen draad,
/// want het slot hoort bij de draad die het nam (zoals bij een eigen proces).
/// </summary>
public sealed class EenmaligTests : IDisposable
{
    private static readonly TimeSpan Ruim = TimeSpan.FromSeconds(10);
    private readonly string map = Path.Combine(Path.GetTempPath(), "sifer-eenmalig-" + Guid.NewGuid().ToString("N"));

    public EenmaligTests() => Directory.CreateDirectory(map);

    public void Dispose() => Directory.Delete(map, recursive: true);

    [Fact]
    public void Een_volgende_start_geeft_zijn_bestanden_aan_de_eerste_ook_als_die_nog_opstart()
    {
        var ontvangen = new BlockingCollection<IReadOnlyList<string>>();
        var afschrift = Bestand("afschrift.sta");
        var factuur = Bestand("factuur.pdf");
        using var eerste = new Start(map);
        eerste.Doe(e => e.Luister());

        // Het venster is er nog niet: het bestand wacht.
        Assert.Null(Start.Probeer(map, [afschrift], herstart: false));
        eerste.Doe(e => e.Koppel(ontvangen.Add));
        Assert.True(ontvangen.TryTake(out var eerder, Ruim));
        Assert.Equal([afschrift], eerder);

        // Daarna komt een volgende meteen door.
        Assert.Null(Start.Probeer(map, [factuur], herstart: false));
        Assert.True(ontvangen.TryTake(out var later, Ruim));
        Assert.Equal([factuur], later);
    }

    [Fact]
    public async Task Opnieuw_starten_wacht_tot_de_vorige_het_slot_loslaat()
    {
        var ontvangen = new BlockingCollection<IReadOnlyList<string>>();
        var vorige = new Start(map);
        vorige.Doe(e =>
        {
            e.Luister();
            e.Koppel(ontvangen.Add);
        });

        // De vorige sluit nog af (bij de kantoorserver tot 5 s): de herstart mag dan niet stoppen.
        var klok = Stopwatch.StartNew();
        var herstart = Task.Run(() => Start.Probeer(map, [], herstart: true));
        await Task.Delay(600);
        Assert.False(herstart.IsCompleted);
        vorige.Dispose();

        using var nieuw = await herstart;
        Assert.NotNull(nieuw);
        Assert.True(klok.Elapsed >= TimeSpan.FromMilliseconds(600));
        Assert.Empty(ontvangen);
    }

    [Fact]
    public async Task Een_start_terwijl_de_vorige_net_sluit_wordt_zelf_de_eerste_met_zijn_bestanden()
    {
        var factuur = Bestand("factuur.pdf");
        var vorige = new Start(map);
        vorige.Doe(e =>
        {
            e.Luister();
            e.Koppel(_ => Assert.Fail("Het venster is al dicht."));
            e.Stop();
        });

        var volgende = Task.Run(() => Start.Probeer(map, [factuur], herstart: false));
        await Task.Delay(600);
        vorige.Dispose();
        using var nieuw = await volgende;
        Assert.NotNull(nieuw);
    }

    [Fact]
    public void Reageert_de_eerste_niet_dan_geeft_een_volgende_start_het_op()
    {
        using var eerste = new Start(map);
        eerste.Doe(e => e.Stop());

        Assert.Throws<TimeoutException>(() => Eenmalig.Begin(map, [Bestand("factuur.pdf")], herstart: false, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Een_herstart_herkent_zich_aan_de_opdrachtregel()
    {
        Assert.True(Eenmalig.IsHerstart([Eenmalig.Herstartoptie]));
        Assert.False(Eenmalig.IsHerstart([Path.Combine(map, "factuur.pdf")]));
        Assert.NotEqual(Eenmalig.Naam(map), Eenmalig.Naam(map + "-proef"));
    }

    private string Bestand(string naam)
    {
        var pad = Path.Combine(map, naam);
        File.WriteAllText(pad, naam);
        return pad;
    }

    /// <summary>Een Sifer die het slot heeft, op een eigen draad (zoals de hoofddraad van een eigen proces).</summary>
    private sealed class Start : IDisposable
    {
        private readonly BlockingCollection<Action<Eenmalig>> opdrachten = [];
        private readonly Thread draad;
        private readonly TaskCompletionSource klaar = new();

        public Start(string map)
        {
            draad = new Thread(() =>
            {
                var eenmalig = Eenmalig.Begin(map, [], herstart: false, Ruim) ?? throw new InvalidOperationException("Geen slot.");
                klaar.SetResult();
                foreach (var opdracht in opdrachten.GetConsumingEnumerable())
                {
                    opdracht(eenmalig);
                }

                eenmalig.Dispose();
            })
            { IsBackground = true };
            draad.Start();
            Assert.True(klaar.Task.Wait(Ruim));
        }

        /// <summary>Begin op de huidige draad, met ruim de tijd.</summary>
        public static Eenmalig? Probeer(string map, IReadOnlyList<string> bestanden, bool herstart) =>
            Eenmalig.Begin(map, bestanden, herstart, Ruim);

        public void Doe(Action<Eenmalig> opdracht)
        {
            using var gedaan = new ManualResetEventSlim();
            opdrachten.Add(e =>
            {
                opdracht(e);
                gedaan.Set();
            });
            Assert.True(gedaan.Wait(Ruim));
        }

        public void Dispose()
        {
            if (!opdrachten.IsAddingCompleted)
            {
                opdrachten.CompleteAdding();
                draad.Join(Ruim);
            }

            opdrachten.Dispose();
        }
    }
}
