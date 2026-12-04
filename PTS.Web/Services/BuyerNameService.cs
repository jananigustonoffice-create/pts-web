namespace PTS.Web.Services;

/// <summary>
/// Gives every buyer ONE standard name. INVENTRY and PTS spell the same buyer differently
/// (BL / BLAKLADER / Blacklader, REVOLUTIONRACE AB / REVOLUTION RACE ...), so any known spelling is mapped to the
/// standard name listed under "BuyerAliases" in appsettings.json. Case, spaces and punctuation are ignored when matching.
/// A name that is not listed is simply shown in capitals as it is.
/// </summary>
public class BuyerNameService
{
    private readonly Dictionary<string, string> _map = new();

    public BuyerNameService(IConfiguration config)
    {
        foreach (var entry in config.GetSection("BuyerAliases").GetChildren())
        {
            var standard = entry.Key.Trim().ToUpperInvariant();
            _map[Key(standard)] = standard;
            foreach (var alias in entry.Get<string[]>() ?? Array.Empty<string>())
                _map[Key(alias)] = standard;
        }
    }

    public string Resolve(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return "(NO NAME)";
        return _map.TryGetValue(Key(trimmed), out var standard) ? standard : trimmed.ToUpperInvariant();
    }

    private static string Key(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
