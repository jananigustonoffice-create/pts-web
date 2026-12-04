using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;

namespace PTS.Web.Services;

public record InventoryColour(string Code, List<string> Sizes);

public record InventoryStyle(string BuyerName, string StyleCode, List<InventoryColour> Colours);

public record InventoryStyleResult(IReadOnlyList<InventoryStyle> Styles, bool Available);

/// <summary>
/// Reads styles from the company INVENTRY database (the same source the legacy PTS desktop app used).
/// Strictly read-only: styles that live there can only be changed in the INVENTRY system.
/// If the connection string is not configured or the server cannot be reached the list is simply empty
/// and <see cref="InventoryStyleResult.Available"/> is false, so the Styles screen keeps working.
/// </summary>
public class InventoryStyleService
{
    private const string CacheKey = "inventory-styles";
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CacheFailureFor = TimeSpan.FromMinutes(1);

    private readonly string? _connectionString;
    private readonly IMemoryCache _cache;
    private readonly ILogger<InventoryStyleService> _logger;

    public InventoryStyleService(IConfiguration config, IMemoryCache cache, ILogger<InventoryStyleService> logger)
    {
        _connectionString = config.GetConnectionString("InventoryConnection");
        _cache = cache;
        _logger = logger;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_connectionString);

    public async Task<InventoryStyleResult> GetAllAsync()
    {
        if (!IsConfigured) return new InventoryStyleResult(Array.Empty<InventoryStyle>(), false);

        if (_cache.TryGetValue(CacheKey, out InventoryStyleResult? cached) && cached is not null)
            return cached;

        InventoryStyleResult result;
        TimeSpan ttl;
        try
        {
            result = new InventoryStyleResult(await LoadAsync(), true);
            ttl = CacheFor;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read styles from the INVENTRY database.");
            result = new InventoryStyleResult(Array.Empty<InventoryStyle>(), false);
            ttl = CacheFailureFor;
        }

        _cache.Set(CacheKey, result, ttl);
        return result;
    }

    /// <summary>True when INVENTRY already has a model with this code. Returns false if INVENTRY can't be reached.</summary>
    public async Task<bool> ModelExistsAsync(string styleCode)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(styleCode)) return false;
        try
        {
            await using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("SELECT COUNT(1) FROM dbo.MODEL WHERE MODEL = @Model", conn);
            cmd.Parameters.AddWithValue("@Model", styleCode.Trim());
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not check INVENTRY for style {Style}.", styleCode);
            return false;
        }
    }

    private async Task<List<InventoryStyle>> LoadAsync()
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();

        // buyer -> model -> colours
        var models = new Dictionary<(string Buyer, string Model), (string BuyerName, SortedSet<string> Colours)>();
        const string modelSql = @"
            SELECT m.BUYER_CODE, b.BUYER_NAME, m.MODEL, ms.COLOR
            FROM dbo.MODEL m
            INNER JOIN dbo.BUYER b ON m.BUYER_CODE = b.BUYER_CODE
            LEFT JOIN dbo.MODEL_STYLE ms ON m.BUYER_CODE = ms.BUYER_CODE AND m.MODEL = ms.MODEL";
        await using (var cmd = new SqlCommand(modelSql, conn))
        await using (var rd = await cmd.ExecuteReaderAsync())
        {
            while (await rd.ReadAsync())
            {
                var model = Clean(rd, 2);
                if (model.Length == 0) continue;
                var key = (Clean(rd, 0), model);
                if (!models.TryGetValue(key, out var entry))
                {
                    entry = (Clean(rd, 1), new SortedSet<string>(StringComparer.OrdinalIgnoreCase));
                    models[key] = entry;
                }
                var colour = Clean(rd, 3);
                if (colour.Length > 0) entry.Colours.Add(colour.ToUpperInvariant());
            }
        }

        // model -> sizes (INVENTRY keeps sizes per model, not per colour)
        var sizes = new Dictionary<(string Buyer, string Model), List<string>>();
        const string sizeSql = "SELECT BUYER_CODE, MODEL, SIZE_NO FROM dbo.MODEL_SIZE";
        await using (var cmd = new SqlCommand(sizeSql, conn))
        await using (var rd = await cmd.ExecuteReaderAsync())
        {
            while (await rd.ReadAsync())
            {
                var size = Clean(rd, 2).ToUpperInvariant();
                if (size.Length == 0) continue;
                var key = (Clean(rd, 0), Clean(rd, 1));
                if (!sizes.TryGetValue(key, out var list)) sizes[key] = list = new List<string>();
                if (!list.Contains(size)) list.Add(size);
            }
        }

        return models
            .Select(kv =>
            {
                var sizeList = sizes.TryGetValue(kv.Key, out var s)
                    ? s.OrderBy(SizeSorter.SortOrderFor).ThenBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()
                    : new List<string>();
                var colours = kv.Value.Colours
                    .Select(c => new InventoryColour(c, sizeList))
                    .ToList();
                return new InventoryStyle(kv.Value.BuyerName.ToUpperInvariant(), kv.Key.Model.ToUpperInvariant(), colours);
            })
            .OrderBy(s => s.BuyerName).ThenBy(s => s.StyleCode)
            .ToList();
    }

    private static string Clean(SqlDataReader rd, int i) => rd.IsDBNull(i) ? "" : rd.GetValue(i).ToString()!.Trim();
}
