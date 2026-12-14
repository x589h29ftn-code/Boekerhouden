using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Grootboek;

namespace Boekerhouden.Administratie.Tests.Praktijk;

/// <summary>
/// Wat in een administratie altijd moet kloppen, wat er ook gebeurd is: elke proefbalans in evenwicht, debiteuren en
/// crediteuren gelijk aan de openstaande posten, de bank in het grootboek gelijk aan het afschrift, de keten intact, de
/// btw sluit aan en de activastaat sluit op het grootboek. Geeft de afwijkingen (leeg = alles klopt).
/// </summary>
internal static class Invarianten
{
    public static async Task<List<string>> Controleer(AdministratieFixture app, Uitvoerder wie, Guid id, string wanneer)
    {
        var fouten = new List<string>();
        var grootboek = app.Dienst<GrootboekDienst>();
        var jaren = await grootboek.Boekjaren(wie, id);
        if (jaren.Count == 0)
        {
            return fouten;
        }

        var schema = await grootboek.Schema(wie, id);
        foreach (var jaar in jaren)
        {
            var proef = await grootboek.Proefbalans(wie, id, jaar);
            if (proef.Regels.Sum(r => r.Saldo) is var som && som != 0)
            {
                fouten.Add($"{wanneer}: proefbalans {jaar} niet in evenwicht ({som}).");
            }

            // Debiteuren en crediteuren per jaareinde gelijk aan de openstaande posten op die dag.
            var peil = new DateOnly(jaar, 12, 31);
            decimal Saldo(Rekeningfunctie functie) => schema.MetFunctie(functie).Sum(r => proef.Regels.FirstOrDefault(x => x.Rekening.Nummer == r.Nummer)?.Saldo ?? 0m);
            var openposten = app.Dienst<OpenpostenDienst>();
            var debiteurenlijst = await openposten.Debiteuren(wie, id, peil);
            var crediteurenlijst = await openposten.Crediteuren(wie, id, peil);
            var debiteuren = debiteurenlijst.Relaties.SelectMany(r => r.Posten).Sum(p => p.Openstaand);
            var crediteuren = crediteurenlijst.Relaties.SelectMany(r => r.Posten).Sum(p => p.Openstaand);

            // Wat onder een post als betaling staat (de boekingen en een verrekening), telt op tot Betaald.
            foreach (var (soort, lijst) in new[] { ("debiteuren", debiteurenlijst), ("crediteuren", crediteurenlijst) })
            {
                foreach (var (relatie, post) in lijst.Relaties.SelectMany(r => r.Posten.Select(p => (r.Relatie, p))).Where(x => x.p.Bewegingen.Sum(b => b.Bedrag) != x.p.Betaald))
                {
                    fouten.Add($"{wanneer}: {soort} {jaar} {relatie} {post.Factuurnummer}: betaald {post.Betaald}, bewegingen {post.Bewegingen.Sum(b => b.Bedrag)}.");
                }
            }
            if (Saldo(Rekeningfunctie.Debiteuren) != debiteuren)
            {
                fouten.Add($"{wanneer}: debiteuren {jaar} grootboek {Saldo(Rekeningfunctie.Debiteuren)}, openstaande posten {debiteuren}.");
            }

            if (-Saldo(Rekeningfunctie.Crediteuren) != crediteuren)
            {
                fouten.Add($"{wanneer}: crediteuren {jaar} grootboek {-Saldo(Rekeningfunctie.Crediteuren)}, openstaande posten {crediteuren}.");
            }

            foreach (var a in (await app.Dienst<BtwaangifteDienst>().Jaar(wie, id, jaar)).Aansluitingen.Where(a => a.Verschil != 0))
            {
                fouten.Add($"{wanneer}: btw-aansluiting {a.Van:dd-MM-yyyy} t/m {a.Tot:dd-MM-yyyy} verschil {a.Verschil}.");
            }

            foreach (var groep in (await app.Dienst<ActivaDienst>().Activastaat(wie, id, jaar)).Where(g => !g.Sluit))
            {
                fouten.Add($"{wanneer}: activastaat {jaar} {groep.Activarekening} sluit niet (aanschaf {groep.GrootboekAanschaf}/{groep.Totaal.AanschafEind}, afschrijving {groep.GrootboekAfschrijving}/{groep.Totaal.AfschrijvingEind}).");
            }
        }

        // Ver na het laatste jaar: elke openstaande post in de lijst staat precies zo open bij het afletteren in de bank
        // (en andersom), zodat de lijst en de bank nooit iets anders zeggen.
        var later = new DateOnly(jaren.Max() + 5, 12, 31);
        var inBank = (await app.Dienst<BankDienst>().OpenPosten(wie, id)).ToDictionary(p => p.Id);
        var inLijst = new Dictionary<Guid, decimal>();
        foreach (var (inkoop, lijst) in new[] { (false, await app.Dienst<OpenpostenDienst>().Debiteuren(wie, id, later)), (true, await app.Dienst<OpenpostenDienst>().Crediteuren(wie, id, later)) })
        {
            foreach (var post in lijst.Relaties.SelectMany(r => r.Posten).Where(p => p.Id != Guid.Empty))
            {
                inLijst[post.Id] = inkoop ? -post.Openstaand : post.Openstaand;
            }
        }

        foreach (var (post, bedrag) in inLijst.Where(x => inBank.GetValueOrDefault(x.Key)?.Openstaand != x.Value))
        {
            fouten.Add($"{wanneer}: post {post} staat in de lijst op {bedrag}, bij de bank op {inBank.GetValueOrDefault(post)?.Openstaand.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "niets"}.");
        }

        foreach (var post in inBank.Values.Where(p => !inLijst.ContainsKey(p.Id)))
        {
            fouten.Add($"{wanneer}: {post.Relatie} {post.Factuurnummer} staat bij de bank open ({post.Openstaand}), niet in de lijst.");
        }

        foreach (var b in (await app.Dienst<BankDienst>().Stand(wie, id)).Where(b => b.Saldo is not null && b.TeVerwerken == 0 && b.Grootboek != b.Saldo))
        {
            fouten.Add($"{wanneer}: bank {b.Dagboek} grootboek {b.Grootboek}, afschrift {b.Saldo}.");
        }

        if (await grootboek.ControleerKeten(wie, id) is { Count: > 0 } keten)
        {
            fouten.Add($"{wanneer}: keten gebroken bij {string.Join(", ", keten)}.");
        }

        return fouten;
    }
}
