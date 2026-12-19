using Boekerhouden.App.Schermen.Gegevens;
using Microsoft.AspNetCore.Components;

namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>
/// De basis van een scherm met gegevens: de toestand, de gegevens en de navigatie, en opnieuw laden als er een andere
/// administratie gekozen wordt terwijl het scherm open is.
/// </summary>
public abstract class Scherm : ComponentBase, IDisposable
{
    [Inject]
    protected AppStand Stand { get; set; } = default!;

    [Inject]
    protected IAppGegevens Gegevens { get; set; } = default!;

    [Inject]
    protected NavigationManager Navigatie { get; set; } = default!;

    protected Guid Administratie => Stand.Huidige?.Id ?? Guid.Empty;

    protected Klantrol Rol => Stand.Rol;

    protected DateTimeOffset Nu => Stand.Nu;

    protected DateOnly Vandaag => Stand.Vandaag;

    protected override async Task OnInitializedAsync()
    {
        Stand.Gewisseld += Gewisseld;
        await Laad();
    }

    /// <summary>Haalt de gegevens van het scherm op (bij openen en na het wisselen van administratie).</summary>
    protected virtual Task Laad() => Task.CompletedTask;

    /// <summary>Voert iets uit op de draad van dit scherm en tekent het daarna opnieuw (voor werk op de achtergrond).</summary>
    internal Task VoerUit(Func<Task> werk) => InvokeAsync(async () =>
    {
        await werk();
        StateHasChanged();
    });

    private Task Gewisseld() => InvokeAsync(async () =>
    {
        await Laad();
        StateHasChanged();
    });

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool opruimen)
    {
        if (opruimen)
        {
            Stand.Gewisseld -= Gewisseld;
        }
    }
}
