namespace PTS.Web.Services;

// Mirrors the legacy WinForms SortSizes() ordering: numeric sizes first (ascending),
// then the standard XS..6XL run, then anything else alphabetically.
public static class SizeSorter
{
    private static readonly string[] StandardOrder =
        { "XS", "S", "M", "L", "XL", "XXL", "2XL", "3XL", "4XL", "5XL", "6XL" };

    public static int SortOrderFor(string sizeCode)
    {
        var code = sizeCode.Trim().ToUpperInvariant();

        if (int.TryParse(code, out var numeric))
            return numeric;

        var standardIndex = Array.IndexOf(StandardOrder, code);
        if (standardIndex >= 0)
            return 10000 + standardIndex;

        return 20000 + code.GetHashCode() % 1000;
    }

    public static List<string> ParseCsv(string sizesCsv) =>
        sizesCsv.Split(new[] { ',', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(SortOrderFor)
            .ToList();
}
