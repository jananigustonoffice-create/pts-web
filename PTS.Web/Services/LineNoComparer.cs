using System.Text.RegularExpressions;

namespace PTS.Web.Services;

// Sorts line numbers the way people read them: 1, 2, 3 ... 10 (not 1, 10, 2), and DEFAULT-2 before DEFAULT-10.
public sealed class LineNoComparer : IComparer<string?>
{
    public static readonly LineNoComparer Instance = new();

    private static readonly Regex Chunk = new(@"\d+|\D+", RegexOptions.Compiled);

    private static long? FirstNumber(string s)
    {
        var m = Regex.Match(s, @"\d+");
        return m.Success && long.TryParse(m.Value, out var n) ? n : null;
    }

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        // the line NUMBER decides first (DEFAULT-1 before COMPONENT-13), the name only breaks ties; names without a number go last
        var nx = FirstNumber(x);
        var ny = FirstNumber(y);
        if (nx.HasValue && ny.HasValue && nx.Value != ny.Value) return nx.Value.CompareTo(ny.Value);
        if (nx.HasValue != ny.HasValue) return nx.HasValue ? -1 : 1;

        var a = Chunk.Matches(x);
        var b = Chunk.Matches(y);
        for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
        {
            var p = a[i].Value;
            var q = b[i].Value;
            int c;
            if (char.IsDigit(p[0]) && char.IsDigit(q[0]))
            {
                var pt = p.TrimStart('0');
                var qt = q.TrimStart('0');
                c = pt.Length != qt.Length ? pt.Length.CompareTo(qt.Length) : string.CompareOrdinal(pt, qt);
            }
            else if (char.IsDigit(p[0]) != char.IsDigit(q[0]))
            {
                c = char.IsDigit(p[0]) ? -1 : 1;     // a plain number sorts before a name
            }
            else
            {
                c = string.Compare(p, q, StringComparison.OrdinalIgnoreCase);
            }
            if (c != 0) return c;
        }
        return a.Count.CompareTo(b.Count);
    }
}
