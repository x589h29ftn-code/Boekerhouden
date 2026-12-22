using Boekerhouden.Administratie.Data;
using Microsoft.AspNetCore.StaticAssets;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Een tweede stap is verplicht: voor een beheerder de authenticator-app (beveiliging B1), voor ieder ander die of een
/// passkey (<see cref="Passkeybeleid.TweedeStapOntbreekt"/>). Zolang die er niet is, kan de gebruiker alleen naar de
/// pagina om hem in te stellen. Net zo voor wie met "alleen passkeys" nog geen passkey heeft
/// (<see cref="Passkeybeleid"/>). Statische bestanden, uitloggen en passkeys blijven bereikbaar.
/// </summary>
public sealed class TweestapVerplicht(RequestDelegate volgende)
{
    public const string Pad = "/account/beveiliging";

    private static readonly string[] Vrij = [Pad, "/account/uitloggen", "/account/passkey", WachtwoordWijzigenVerplicht.Pad, "/_framework", "/_blazor", "/_content"];

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var gebruiker = context.User;
        var verplicht = gebruiker.Identity?.IsAuthenticated == true
                        && ((gebruiker.IsInRole(Rollen.Beheerder) && !gebruiker.HasClaim(AdministratieClaims.TweestapAan, "true"))
                            || gebruiker.HasClaim(AdministratieClaims.TweedeStapOntbreekt, "true")
                            || gebruiker.HasClaim(AdministratieClaims.PasskeyOntbreekt, "true"));
        var pad = context.Request.Path;
        if (verplicht && !IsStatisch(context) && HttpMethods.IsGet(context.Request.Method)
            && !Vrij.Any(v => pad.StartsWithSegments(v, StringComparison.OrdinalIgnoreCase)))
        {
            context.Response.Redirect(Pad);
            return Task.CompletedTask;
        }

        return volgende(context);
    }

    /// <summary>
    /// Een statisch bestand (stijl, script), herkend aan het eindpunt en niet aan een punt in het adres: een relatie
    /// "x.y" of een boekstuk "2026.1" is gewoon een pagina, en die mag er hier niet tussendoor.
    /// </summary>
    internal static bool IsStatisch(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<StaticAssetDescriptor>() is not null;
}
