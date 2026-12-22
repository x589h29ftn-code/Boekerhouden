using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Werkt iemand in een open scherm, dan gaat dat over de verbinding van Blazor en niet met nieuwe verzoeken: het cookie
/// merkt er niets van. Elke handeling (klikken, typen, een andere pagina) houdt daarom hier de sessie in leven
/// (<see cref="SessieDienst.Handeling"/>); een scherm dat alleen openstaat niet.
/// </summary>
public sealed class Sessieactiviteit(AuthenticationStateProvider authenticatie, SessieDienst sessies) : CircuitHandler
{
    private Guid? sessie;
    private bool bekend;

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken) =>
        authenticatie is HervaliderendeAuthenticatieStatus status ? status.Volg() : Task.CompletedTask;

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            if (!bekend)
            {
                sessie = (await authenticatie.GetAuthenticationStateAsync()).User.SessieId();
                bekend = true;
            }

            if (sessie is { } id)
            {
                await sessies.Handeling(id);
            }

            await next(context);
        };
}
