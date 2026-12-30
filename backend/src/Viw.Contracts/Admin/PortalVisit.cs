using System.ComponentModel.DataAnnotations;

namespace Viw.Contracts.Admin;

/// <summary>Visualização do portal enviada pelo MVC, sem dados de autenticação.</summary>
public sealed record PortalVisit(Guid Visitor,
    [Required, MaxLength(400)] string Path,
    [Required, MaxLength(64)] string Device,
    [MaxLength(100)] string? Location,
    [MaxLength(100)] string? SearchTerm = null)
{
    /// <summary>Conserva somente categorias aproximadas, não o User-Agent original.</summary>
    public static string Describe(string agent)
    {
        bool Has(string text) => agent.Contains(text, StringComparison.OrdinalIgnoreCase);
        var os = Has("Android") ? "Android" : Has("iPhone") || Has("iPad") ? "iOS" :
            Has("Windows") ? "Windows" : Has("Macintosh") ? "macOS" : Has("Linux") ? "Linux" : "Outro";
        var browser = Has("Edg") ? "Edge" : Has("OPR/") ? "Opera" : Has("Firefox/") || Has("FxiOS/") ? "Firefox" :
            Has("Chrome/") || Has("CriOS/") ? "Chrome" : Has("Safari/") ? "Safari" : "Outro";
        var device = Has("bot") || Has("crawler") ? "Robô" : Has("iPad") || (Has("Android") && !Has("Mobile")) ?
            "Tablet" : Has("Mobile") || Has("iPhone") ? "Celular" : os == "Outro" ? "Outro" : "Computador";
        return $"{device} · {os} · {browser}";
    }

    /// <summary>Localidade opcional declarada pela borda. Nunca usada para autorização.</summary>
    public static string? Place(string city, string country)
    {
        if (country.Length != 2 || !country.All(char.IsAsciiLetter) || country is "XX" or "T1") return null;
        return city.Length is > 0 and <= 90 && !city.Any(char.IsControl) ? $"{city}, {country}" : country;
    }
}
