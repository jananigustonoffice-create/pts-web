using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PTS.Web.Models;

public static class FactoryRegion
{
    public const string SriLanka = "Sri Lanka";
    public const string International = "International";
    public static readonly string[] All = { SriLanka, International };
}

public class Factory
{
    public int FactoryId { get; set; }

    [Required, StringLength(10)]
    public string FactoryCode { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string FactoryName { get; set; } = string.Empty;

    // Hours worked per day, e.g. 10.
    [Column(TypeName = "decimal(6,2)")]
    public decimal WorkingHours { get; set; }

    // Was the undocumented "CTime" column found on the live Factory table; used in efficiency math (Excel dashboard).
    [Column(TypeName = "decimal(6,2)")]
    public decimal CycleTime { get; set; }

    public int NoOfLines { get; set; }

    // Where the factory is: "Sri Lanka" or "International" (used to split the factory list into views).
    [Required, StringLength(20)]
    public string Region { get; set; } = FactoryRegion.SriLanka;

    // Optional special note shown highlighted on the factory card (e.g. "Closed on Sundays").
    [StringLength(250)]
    public string? Note { get; set; }

    public DateTime CreatedDate { get; set; } = DateTime.Now;
    public DateTime? ModifiedDate { get; set; }

    public ICollection<FactoryLine> Lines { get; set; } = new List<FactoryLine>();
}
