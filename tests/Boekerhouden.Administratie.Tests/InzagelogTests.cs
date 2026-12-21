using System.Net;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Inzage vastleggen (beveiliging §4.14): documenten en downloads staan in het wijzigingslog, één keer per keer
/// bekijken; bij ongewoon veel komt er een signaal voor de beheerder, en boven de grens weigert Sifer documenten.
/// </summary>
public sealed class InzagelogTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Fact]
    public async Task Een_download_staat_in_het_log_met_administratie_en_wat_het_was()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie("Inzage BV");

        await app.Dienst<OverzichtDienst>().KolommenbalansExcel(beheerder, id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        await app.Dienst<OpenpostenDienst>().CrediteurenExcel(beheerder, id, new DateOnly(2026, 12, 31));

        var regels = await Regels(beheerder, AuditActies.ExportGemaakt);
        Assert.Contains(regels, r => r.AdministratieId == id && r.Onderwerp == "Kolommenbalans (Excel)");
        Assert.Contains(regels, r => r.AdministratieId == id && r.Onderwerp == "Openstaande crediteuren (Excel)");
    }

    [Fact]
    public async Task Een_buitenstaander_krijgt_geen_export_en_er_staat_niets_in_het_log()
    {
        await app.Beheerder();
        var id = await app.Administratie("Niet van jou BV");
        var buiten = await app.Gebruiker("Bert Buiten");

        await Assert.ThrowsAsync<GeenToegangException>(() => app.Dienst<OverzichtDienst>().KolommenbalansExcel(buiten, id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));

        Assert.Empty(await Regels(buiten, AuditActies.ExportGemaakt));
    }

    [Fact]
    public async Task Een_document_bekijken_telt_een_keer_ook_als_de_viewer_het_in_delen_haalt()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie("Documenten BV");
        var gelezen = await app.Dienst<InkoopDienst>().Lees(beheerder, id, new MemoryStream(InkoopTests.Belnet()), "belnet.xml", "application/xml");
        var pad = new Uri($"/a/{id}/documenten/{gelezen.DocumentId}", UriKind.Relative);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        await Aanmelden.LogInMetCode(client, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, await app.Tweestap(beheerder), "/");
        var voor = (await Regels(beheerder, AuditActies.DocumentBekeken)).Count;

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(pad)).StatusCode);
        using var deel = new HttpRequestMessage(HttpMethod.Get, pad);
        deel.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(100, 199);
        await client.SendAsync(deel);

        var regels = await Regels(beheerder, AuditActies.DocumentBekeken);
        Assert.Equal(voor + 1, regels.Count);
        Assert.Equal("belnet.xml", regels[0].Onderwerp);
        Assert.Equal(id, regels[0].AdministratieId);
    }

    [Fact]
    public async Task Een_document_vanaf_byte_een_ophalen_gaat_niet_ongemerkt()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie("Omweg BV");
        var gelezen = await app.Dienst<InkoopDienst>().Lees(beheerder, id, new MemoryStream(InkoopTests.Belnet()), "belnet.xml", "application/xml");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        await Aanmelden.LogInMetCode(client, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, await app.Tweestap(beheerder), "/");
        var voor = (await Regels(beheerder, AuditActies.DocumentBekeken)).Count;

        using var omweg = new HttpRequestMessage(HttpMethod.Get, new Uri($"/a/{id}/documenten/{gelezen.DocumentId}", UriKind.Relative));
        omweg.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(1, null);
        await client.SendAsync(omweg);

        Assert.Equal(voor + 1, (await Regels(beheerder, AuditActies.DocumentBekeken)).Count);
    }

    [Fact]
    public async Task Ook_de_losse_viewer_telt_en_het_scherm_laat_inzage_standaard_weg()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie("Losse viewer BV");
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(beheerder, id, new MemoryStream(Documenten.Tests.FictieveStapel.Pdf()), "stapel.pdf", "application/pdf");

        Assert.NotNull(await inkoop.Beeld(beheerder, id, gelezen.DocumentId!.Value));

        var log = app.Dienst<AuditDienst>();
        Assert.Contains(await log.Recent(aantal: 5000), r => r.Actie == AuditActies.DocumentBekeken && r.AdministratieId == id);
        var scherm = await log.Recent(aantal: 5000, inzage: false);
        Assert.DoesNotContain(scherm, r => r.Actie is AuditActies.DocumentBekeken or AuditActies.ExportGemaakt);
        Assert.Contains(scherm, r => r.AdministratieId == id);

        // Verder terugbladeren: de volgende bladzijde sluit aan, zonder overlap.
        var eerste = await log.Recent(aantal: 3);
        var tweede = await log.Recent(aantal: 3, voor: eerste[^1].Id);
        Assert.Equal((await log.Recent(aantal: 6)).Select(r => r.Id), eerste.Concat(tweede).Select(r => r.Id));
    }

    [Fact]
    public async Task Bij_ongewoon_veel_komt_er_een_signaal_en_boven_de_grens_geen_documenten_meer()
    {
        await app.Beheerder();
        var id = await app.Administratie("Leeghalen BV");
        var wie = await app.Gebruiker("Lena Leeghalen");
        var inzage = app.Dienst<Inzagelog>();

        // Op de grens: nog geen signaal.
        await Vul(wie, id, Inzagelog.Signaalgrens - 1);
        await inzage.Document(wie, id, Guid.NewGuid(), "factuur.pdf");
        Assert.DoesNotContain(await inzage.Signalen(), s => s.GebruikerId == wie.Id);

        // Erboven: één signaal, ook als de teller door gelijktijdige verzoeken een getal overslaat.
        await Vul(wie, id, 3);
        await inzage.Document(wie, id, Guid.NewGuid(), "factuur.pdf");
        await inzage.Document(wie, id, Guid.NewGuid(), "factuur.pdf");
        Assert.Single(await inzage.Signalen(), s => s.GebruikerId == wie.Id);
        Assert.True(await inzage.MagNogDocumenten(wie));

        // Boven het maximum: geen documenten meer, en één regel dat het geweigerd is.
        await Vul(wie, id, Inzagelog.Maximum);
        Assert.False(await inzage.MagNogDocumenten(wie));
        await inzage.Weiger(wie, id);
        await inzage.Weiger(wie, id);
        Assert.Single(await Regels(wie, AuditActies.InzageGeweigerd));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("bytes=0-", false)]
    [InlineData("bytes=0-65535", false)]
    [InlineData("bytes=65536-131071", true)]
    [InlineData("bytes=1-", true)]
    [InlineData("bytes=-500", true)]
    public void Een_vervolgdeel_begint_niet_bij_het_begin(string? bereik, bool vervolg)
    {
        var context = new DefaultHttpContext();
        if (bereik is not null)
        {
            context.Request.Headers.Range = bereik;
        }

        Assert.Equal(vervolg, Inzagelog.IsVervolgdeel(context.Request));
    }

    /// <summary>Zoveel keer "document bekeken" in het log, in één keer (sneller dan elk apart).</summary>
    private async Task Vul(Uitvoerder wie, Guid administratie, int aantal)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AdministratieDbContext>>().CreateDbContextAsync();
        var nu = DateTimeOffset.UtcNow;
        db.AuditRegels.AddRange(Enumerable.Range(0, aantal).Select(_ => new AuditRegel
        {
            Tijdstip = nu,
            GebruikerId = wie.Id,
            Gebruiker = wie.Naam,
            AdministratieId = administratie,
            Actie = AuditActies.DocumentBekeken,
            Onderwerp = "factuur.pdf",
        }));
        await db.SaveChangesAsync();
    }

    private async Task<List<AuditRegel>> Regels(Uitvoerder wie, string actie) =>
        [.. (await app.Dienst<AuditDienst>().Recent(aantal: 5000)).Where(r => r.GebruikerId == wie.Id && r.Actie == actie)];
}
