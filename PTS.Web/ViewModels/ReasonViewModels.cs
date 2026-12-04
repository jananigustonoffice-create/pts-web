using System.ComponentModel.DataAnnotations;

namespace PTS.Web.ViewModels;

public class ReasonFormViewModel
{
    public int DepartmentReasonId { get; set; }

    [Required(ErrorMessage = "Choose or type a department."), StringLength(50)]
    public string Department { get; set; } = string.Empty;

    [Required(ErrorMessage = "Type the reason."), StringLength(100)]
    public string Reason { get; set; } = string.Empty;

    public List<string> DepartmentOptions { get; set; } = new();
}

public class ReasonListViewModel
{
    public List<Models.DepartmentReason> Items { get; set; } = new();
    public List<(string Department, int Count)> Tabs { get; set; } = new();
    public string? Query { get; set; }
    public string? Department { get; set; }
    public int AllCount { get; set; }

    // paging
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public int ShownCount { get; set; }          // rows after the search and the department tab, before paging
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(ShownCount / (double)PageSize));
}
