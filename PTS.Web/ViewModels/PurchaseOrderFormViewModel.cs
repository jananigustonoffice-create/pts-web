using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class PurchaseOrderSizeRowViewModel
{
    [Required, StringLength(20)]
    public string SizeCode { get; set; } = string.Empty;

    [Range(0, 1000000)]
    public int Qty { get; set; }
}

public class PurchaseOrderFormViewModel
{
    public int PurchaseOrderId { get; set; }

    [Required]
    public int StyleId { get; set; }

    public int? StyleColorId { get; set; }

    [Required, StringLength(50)]
    public string PONumber { get; set; } = string.Empty;

    [Range(0, 100)]
    public decimal Tolerance { get; set; }

    public List<PurchaseOrderSizeRowViewModel> Sizes { get; set; } = new();

    public List<StyleOption> StyleOptions { get; set; } = new();
}

public class StyleOption
{
    public int StyleId { get; set; }
    public string StyleCode { get; set; } = string.Empty;
    public List<StyleColorOption> Colors { get; set; } = new();
}

public class StyleColorOption
{
    public int StyleColorId { get; set; }
    public string ColorCode { get; set; } = string.Empty;
    public List<string> Sizes { get; set; } = new();
}
