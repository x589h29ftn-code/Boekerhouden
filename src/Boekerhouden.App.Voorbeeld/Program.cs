using System.Globalization;
using Boekerhouden.App.Schermen;
using Boekerhouden.App.Schermen.Gegevens;
using Boekerhouden.App.Voorbeeld;
using Microsoft.AspNetCore.Components.Web;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();

// Een vaste klok (Voorbeeld:Nu), zodat "vandaag", "gisteren" en de vervaldatums bij de verzonnen gegevens passen en
// schermafbeeldingen elke keer hetzelfde zijn. Leeg = de echte klok.
var nu = builder.Configuration["Voorbeeld:Nu"];
builder.Services.AddSingleton<TimeProvider>(string.IsNullOrWhiteSpace(nu)
    ? TimeProvider.System
    : new VasteKlok(DateTimeOffset.Parse(nu, CultureInfo.InvariantCulture)));

// Per sessie eigen verzonnen gegevens: versturen en antwoorden blijven binnen die sessie.
builder.Services.AddScoped<IAppGegevens, Voorbeeldgegevens>();
builder.Services.AddScoped<AppStand>();

var app = builder.Build();

// Zonder vooraf renderen, zoals in de app (MAUI rendert niets vooraf): de schermen komen pas binnen als ze er echt
// zijn, met hun beweging. De tests zetten Voorbeeld:Vooraf aan en lezen dan de HTML.
Pagina.Modus = new InteractiveServerRenderMode(prerender: app.Configuration.GetValue("Voorbeeld:Vooraf", false));

app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<Pagina>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(Routes).Assembly);

await app.RunAsync();

/// <summary>Toegankelijk voor WebApplicationFactory in de tests.</summary>
public partial class Program;
