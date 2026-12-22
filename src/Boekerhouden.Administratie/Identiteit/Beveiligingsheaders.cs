namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Beveiligingsheaders op elk antwoord (beveiliging §4.7): de pagina mag niet in een frame (clickjacking), de browser
/// raadt geen bestandstypen, verwijzingen gaan niet naar buiten, en camera, microfoon en locatie staan uit. De
/// Content-Security-Policy staat alleen bronnen van de eigen site toe; Blazor heeft inline-stijlen en een websocket
/// nodig. Wat van Sifer komt, blijft niet in de browser achter (<c>no-store</c>): na het uitloggen haalt de terugknop op
/// een gedeelde pc geen cijfers meer terug. Alleen de vaste bestanden (stijl, scripts) mogen bewaard worden.
/// </summary>
public sealed class Beveiligingsheaders(RequestDelegate volgende)
{
    public const string Beleid =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "connect-src 'self'; font-src 'self' data:; frame-ancestors 'none'; form-action 'self'; base-uri 'self'; object-src 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = Beleid;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "same-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        context.Response.OnStarting(static state =>
        {
            var antwoord = (HttpContext)state;
            if (!TweestapVerplicht.IsStatisch(antwoord))
            {
                antwoord.Response.Headers.CacheControl = "no-store";
            }

            return Task.CompletedTask;
        }, context);
        return volgende(context);
    }
}
