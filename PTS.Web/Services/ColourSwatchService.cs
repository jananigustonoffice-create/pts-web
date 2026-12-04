using System.Text.RegularExpressions;

namespace PTS.Web.Services;

/// <summary>
/// Works out the real colour to show in the small square next to a colour name on the Styles screen.
///  - Names are read by their colour words: "Atlantic Navy (GKV)" is navy, "ANTHRACITE/BLACK" is two-tone, "DARK NIGHT BLUE" is dark blue.
///  - Numeric supplier codes (9900, 3389 ...) say nothing about the colour, so they are looked up in the "ColourCodes"
///    list in appsettings.json. A code that is not listed gets a plain outlined square rather than a wrong colour.
/// </summary>
public class ColourSwatchService
{
    private static readonly Regex HexColour = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
    private static readonly Regex Bracketed = new(@"\(.*?\)", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BLACK"] = "#1b1b1b", ["JET"] = "#1b1b1b", ["ANTHRACITE"] = "#34383d", ["CHARCOAL"] = "#3a3f45",
        ["WHITE"] = "#ffffff", ["CREAM"] = "#f3ead2", ["IVORY"] = "#f6f0dc", ["SILVER"] = "#c0c4c8",
        ["GREY"] = "#8e949b", ["GRAY"] = "#8e949b", ["ASH"] = "#a8a9a4", ["STONE"] = "#b7b2a6",
        ["NAVY"] = "#1f2a5c", ["BLUE"] = "#2f6fdb", ["ROYAL"] = "#2347b8", ["SKY"] = "#7cc4f0", ["DENIM"] = "#3b5b8c",
        ["STEEL"] = "#5f7fa0", ["TEAL"] = "#1d8a8a", ["AQUA"] = "#3cc4c4", ["TURQUOISE"] = "#2cc3b6", ["BLUEBERRY"] = "#4f5fa8",
        ["RED"] = "#d62d2d", ["MAROON"] = "#7a1f2b", ["BURGUNDY"] = "#6d1a2b", ["WINE"] = "#6d1a3a",
        ["PINK"] = "#f08fb0", ["ROSE"] = "#e88aa0", ["PURPLE"] = "#7a4bb8", ["LILAC"] = "#c4a8e0", ["GRAPE"] = "#6b3fa0",
        ["GREEN"] = "#2f9e5b", ["LEAF"] = "#4c8c3a", ["OLIVE"] = "#6b7a2c", ["FOREST"] = "#1f5a3a", ["SAGE"] = "#9fb59a",
        ["MINT"] = "#a6e3c4", ["LIME"] = "#a4d233", ["CAMO"] = "#6d7a4f",
        ["KHAKI"] = "#bfae7a", ["KAHKI"] = "#bfae7a", ["BEIGE"] = "#d9c7a3", ["SAND"] = "#d8c394", ["MOREL"] = "#7a6a55",
        ["BROWN"] = "#7a4a2a", ["MOCHA"] = "#6f4a3a", ["MUD"] = "#6b5546", ["RUST"] = "#b4531f",
        ["ORANGE"] = "#f08a24", ["YELLOW"] = "#f2cf3a", ["POLLEN"] = "#f2cf3a", ["GOLD"] = "#d6a624"
    };

    private readonly Dictionary<string, string> _codes = new(StringComparer.OrdinalIgnoreCase);

    public ColourSwatchService(IConfiguration config)
    {
        foreach (var entry in config.GetSection("ColourCodes").GetChildren())
        {
            if (!string.IsNullOrWhiteSpace(entry.Value) && HexColour.IsMatch(entry.Value))
                _codes[entry.Key.Trim()] = entry.Value;
        }
    }

    /// <summary>The CSS background for the colour square, or null when the colour can't be told from its name.</summary>
    public string? Background(string? colourName)
    {
        var name = Bracketed.Replace(colourName ?? "", "").Trim();
        if (name.Length == 0) return null;

        if (_codes.TryGetValue(name, out var mapped)) return mapped;

        var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(2)
            .Select(PartColour)
            .ToList();
        if (parts.Count == 0 || parts.Any(p => p is null)) return null;
        if (parts.Count == 1 || parts[0] == parts[1]) return parts[0];
        return $"linear-gradient(135deg, {parts[0]} 50%, {parts[1]} 50%)";
    }

    // the last colour word wins ("NIGHT BLUE" is blue, "ASH BROWN" is brown); DARK / LIGHT adjust it
    private static string? PartColour(string part)
    {
        var words = part.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        var hex = words.Reverse().Select(w => Words.GetValueOrDefault(w)).FirstOrDefault(h => h is not null);
        if (hex is null) return null;

        if (words.Any(w => w.Equals("DARK", StringComparison.OrdinalIgnoreCase))) return Mix(hex, 0, 0.35);
        if (words.Any(w => w.Equals("LIGHT", StringComparison.OrdinalIgnoreCase))) return Mix(hex, 255, 0.4);
        return hex;
    }

    private static string Mix(string hex, int target, double amount)
    {
        int Channel(int start) =>
            (int)Math.Round(Convert.ToInt32(hex.Substring(start, 2), 16) * (1 - amount) + target * amount);
        return $"#{Channel(1):x2}{Channel(3):x2}{Channel(5):x2}";
    }
}
