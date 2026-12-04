namespace PTS.Web.ViewModels;

public record PurchaseOrderRow(int PurchaseOrderId, string PONumber, string StyleCode, string BuyerName, string Colour, int Quantity, decimal Tolerance);

public class PurchaseOrderListViewModel
{
    public List<PurchaseOrderRow> Items { get; set; } = new();
    public List<StyleBuyerTab> Tabs { get; set; } = new();
    public string? Query { get; set; }
    public string? Buyer { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 15;
    public int TotalCount { get; set; }
    public int AllCount { get; set; }
    public int TotalQuantity { get; set; }
    public int StyleCount { get; set; }

    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public int FirstItem => TotalCount == 0 ? 0 : (Page - 1) * PageSize + 1;
    public int LastItem => Math.Min(Page * PageSize, TotalCount);
}
