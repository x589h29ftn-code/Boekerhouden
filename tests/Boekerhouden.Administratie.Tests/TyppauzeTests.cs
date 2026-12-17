using Boekerhouden.Administratie.Components.Gedeeld;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Het zoekvenster zoekt pas als de gebruiker even stopt met typen, en een nieuwe toets breekt de vorige zoekopdracht
/// af, ook als die al loopt: niet bij elke letter de hele administratie doorzoeken.
/// </summary>
public sealed class TyppauzeTests
{
    [Fact]
    public async Task Bij_snel_typen_gaat_alleen_de_laatste_door()
    {
        using var pauze = new Typpauze(TimeSpan.FromMilliseconds(50));
        var gedaan = new List<int>();
        Task<bool> Toets(int nummer) => pauze.Voer(_ =>
        {
            gedaan.Add(nummer);
            return Task.CompletedTask;
        });

        var toetsen = new[] { Toets(1), Toets(2), Toets(3) };
        var klaar = await Task.WhenAll(toetsen);

        Assert.Equal((false, false, true), (klaar[0], klaar[1], klaar[2]));
        Assert.Equal([3], gedaan);
    }

    [Fact]
    public async Task Een_nieuwe_toets_breekt_een_lopende_zoekopdracht_af()
    {
        using var pauze = new Typpauze(TimeSpan.FromMilliseconds(10));
        var gestart = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var eerste = pauze.Voer(async annulering =>
        {
            gestart.SetResult(annulering);
            await Task.Delay(Timeout.Infinite, annulering);
        });
        var token = await gestart.Task;
        Assert.False(token.IsCancellationRequested);

        var tweede = pauze.Voer(_ => Task.CompletedTask);

        Assert.False(await eerste);
        Assert.True(token.IsCancellationRequested);
        Assert.True(await tweede);
    }

    [Fact]
    public async Task Sluiten_breekt_af_wat_nog_wacht_en_een_fout_komt_gewoon_door()
    {
        using var pauze = new Typpauze(TimeSpan.FromMilliseconds(50));
        var uitgevoerd = false;
        var wachtend = pauze.Voer(_ =>
        {
            uitgevoerd = true;
            return Task.CompletedTask;
        });
        pauze.Stop();
        Assert.False(await wachtend);
        Assert.False(uitgevoerd);

        await Assert.ThrowsAsync<InvalidOperationException>(() => pauze.Voer(_ => throw new InvalidOperationException("mis")));
    }
}
