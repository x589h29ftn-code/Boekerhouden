using Boekerhouden.App.Schermen.Gegevens;

namespace Boekerhouden.App.Tests;

/// <summary>Welke tabbladen en schermen een rol en de werkwijze van een administratie geven (mobiele-app.md §3, §7a).</summary>
public sealed class RechtenTests
{
    private static AppAdministratie Adm(Klantrol rol, Werkwijze werkwijze) => new(Guid.NewGuid(), "Test", "B.V.", rol, werkwijze);

    [Theory]
    [InlineData(Klantrol.Ondernemer, Werkwijze.BankEnBonnen, "overzicht,bank,scannen,berichten,meer")]
    [InlineData(Klantrol.Ondernemer, Werkwijze.AlleenUploaden, "overzicht,ingestuurd,scannen,berichten,meer")]
    [InlineData(Klantrol.AlleenInzien, Werkwijze.BankEnBonnen, "overzicht,bank,berichten,meer")]
    [InlineData(Klantrol.AlleenInzien, Werkwijze.AlleenUploaden, "overzicht,ingestuurd,berichten,meer")]
    [InlineData(Klantrol.AlleenAanleveren, Werkwijze.BankEnBonnen, "ingestuurd,scannen,berichten,meer")]
    [InlineData(Klantrol.AlleenAanleveren, Werkwijze.AlleenUploaden, "ingestuurd,scannen,berichten,meer")]
    public void Tabbladen_per_rol_en_werkwijze(Klantrol rol, Werkwijze werkwijze, string verwacht) =>
        Assert.Equal(verwacht, string.Join(',', Tabbladen.Voor(Adm(rol, werkwijze)).Select(t => t.Adres)));

    [Fact]
    public void Wie_alleen_aanlevert_ziet_geen_cijfers_en_geen_bank_ook_niet_bij_de_werkwijze_met_bank()
    {
        var a = Adm(Klantrol.AlleenAanleveren, Werkwijze.BankEnBonnen);
        Assert.False(Rechten.MagCijfers(a.Rol));
        Assert.False(Rechten.ZietBank(a));
        Assert.False(Rechten.MagBankAanvullen(a));
        Assert.Equal("ingestuurd", Rechten.Startpagina(a.Rol));
    }

    [Fact]
    public void Alleen_inzien_ziet_de_bank_maar_vult_niets_aan()
    {
        var a = Adm(Klantrol.AlleenInzien, Werkwijze.BankEnBonnen);
        Assert.True(Rechten.ZietBank(a));
        Assert.False(Rechten.MagBankAanvullen(a));
        Assert.False(Rechten.MagScannen(a.Rol));
    }

    [Theory]
    [InlineData("bank?filter=zonder-bon", "bank")]
    [InlineData("berichten/0000", "berichten")]
    [InlineData("vraag/0000", "berichten")]
    [InlineData("vraag/0000?van=ingestuurd", "meer")]
    [InlineData("ingestuurd/0000", "meer")]
    [InlineData("openstaand", "overzicht")]
    [InlineData("openstaand?van=meer", "meer")]
    [InlineData("verkoopfacturen/20260143", "meer")]
    [InlineData("", "overzicht")]
    public void Het_juiste_tabblad_licht_op_met_bank(string pad, string tab) =>
        Assert.Equal(tab, Tabbladen.Actief(pad, Tabbladen.Voor(Adm(Klantrol.Ondernemer, Werkwijze.BankEnBonnen)))?.Adres);

    [Theory]
    [InlineData("ingestuurd/0000", "ingestuurd")]
    [InlineData("vraag/0000?van=ingestuurd", "ingestuurd")]
    public void Bij_alleen_uploaden_is_ingestuurd_een_tabblad(string pad, string tab) =>
        Assert.Equal(tab, Tabbladen.Actief(pad, Tabbladen.Voor(Adm(Klantrol.Ondernemer, Werkwijze.AlleenUploaden)))?.Adres);
}
