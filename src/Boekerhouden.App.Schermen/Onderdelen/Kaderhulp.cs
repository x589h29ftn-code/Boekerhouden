using Microsoft.AspNetCore.Components;

namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>Wat de kaders uit het adres halen.</summary>
internal static class Kaderhulp
{
    /// <summary>De administratie uit <c>?a=</c> (een link of melding die naar een administratie wijst); anders leeg.</summary>
    public static Guid? Voorkeur(NavigationManager navigatie)
    {
        ArgumentNullException.ThrowIfNull(navigatie);
        var query = new Uri(navigatie.Uri).Query.TrimStart('?');
        foreach (var deel in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var (sleutel, waarde) = (deel.Split('=')[0], deel.Contains('=', StringComparison.Ordinal) ? deel[(deel.IndexOf('=', StringComparison.Ordinal) + 1)..] : "");
            if (sleutel == "a" && Guid.TryParse(Uri.UnescapeDataString(waarde), out var id))
            {
                return id;
            }
        }

        return null;
    }
}
