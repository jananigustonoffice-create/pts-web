namespace PTS.Web.ViewModels;

/// <summary>One buyer tab on the Styles screen with the number of styles it holds.</summary>
public record StyleBuyerTab(string BuyerName, int StyleCount);

public record StyleRowColour(int? StyleColorId, string Code, List<string> Sizes);

/// <summary>
/// One line of the Styles list. Styles created in PTS can be edited; styles that come from the INVENTRY
/// database are shown for reference only (<see cref="FromInventory"/>).
/// </summary>
public class StyleRow
{
    public int? StyleId { get; set; }
    public string StyleCode { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public bool FromInventory { get; set; }
    public List<StyleRowColour> Colours { get; set; } = new();
}

/// <summary>One page of the Styles list plus what the screen needs around it (tabs, totals, paging).</summary>
public class StyleListViewModel
{
    public List<StyleRow> Items { get; set; } = new();
    public List<StyleBuyerTab> Tabs { get; set; } = new();

    public string? Query { get; set; }
    public string? Buyer { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 15;
    public int TotalCount { get; set; }
    public int TotalColours { get; set; }
    public int InventoryCount { get; set; }

    /// <summary>False when the INVENTRY connection is set up but the server could not be read.</summary>
    public bool InventoryAvailable { get; set; } = true;
    public bool InventoryConfigured { get; set; }

    /// <summary>Styles matching the search across every buyer (the "All" tab).</summary>
    public int AllCount => Tabs.Sum(t => t.StyleCount);

    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public int FirstItem => TotalCount == 0 ? 0 : (Page - 1) * PageSize + 1;
    public int LastItem => Math.Min(Page * PageSize, TotalCount);
}
