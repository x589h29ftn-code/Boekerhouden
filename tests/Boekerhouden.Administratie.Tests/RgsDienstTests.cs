using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Tests.Gedeeld;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Het RGS-werkboek van het kantoor inlezen (Beheer): daarna zijn alle codes te kiezen bij het rekeningschema.</summary>
public sealed class RgsDienstTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Fact]
    public async Task De_beheerder_leest_het_werkboek_in_en_een_nieuwe_versie_vervangt_het()
    {
        var wie = await app.Beheerder();
        var rgs = app.Dienst<RgsDienst>();
        var uitkomst = await rgs.LeesIn(wie, RgsTestWerkboek.Maak(), RgsTestWerkboek.Bestandsnaam);
        Assert.True(uitkomst.IsGelukt, string.Join(" ", uitkomst.Fouten));
        var stand = await rgs.Stand();
        Assert.Equal(("3.8", uitkomst.Waarde, RgsTestWerkboek.Bestandsnaam, wie.Naam), (stand.Versie, stand.Aantal, stand.Bestand, stand.Door));

        // Vanaf niveau 3 (rubriek), met de lange omschrijving; niveau 1 en 2 en vervallen codes niet.
        var codes = await rgs.Codes();
        Assert.Contains(codes, c => c.Code == "BMvaBegVvp" && c.Naam == "Verkrijgings- of vervaardigingsprijs bedrijfsgebouwen");
        Assert.DoesNotContain(codes, c => c.Code is "B" or "BIva");
        Assert.DoesNotContain(codes, c => c.Code == "BIvaKouCuh");
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.RgsIngelezen);

        // Nog eens inlezen: dezelfde codes, niet dubbel.
        Assert.True((await rgs.LeesIn(wie, RgsTestWerkboek.Maak(), RgsTestWerkboek.Bestandsnaam)).IsGelukt);
        Assert.Equal(codes.Count, (await rgs.Codes()).Count);
    }

    [Fact]
    public async Task Een_ander_bestand_wordt_geweigerd_en_alleen_de_beheerder_mag_inlezen()
    {
        var rgs = app.Dienst<RgsDienst>();
        var fout = await rgs.LeesIn(await app.Beheerder(), "geen excel"u8.ToArray(), "werkboek.xlsx");
        Assert.False(fout.IsGelukt);
        Assert.NotEmpty(fout.Fouten);
        var medewerker = await app.Gebruiker("Mees Medewerker");
        await Assert.ThrowsAsync<GeenToegangException>(() => rgs.LeesIn(medewerker, RgsTestWerkboek.Maak(), RgsTestWerkboek.Bestandsnaam));
    }
}
