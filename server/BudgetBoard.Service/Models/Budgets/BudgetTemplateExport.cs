namespace BudgetBoard.Service.Models;

public class BudgetTemplateExport
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = string.Empty;
    public DateTime ExportedAt { get; set; } = DateTime.UtcNow;
    public List<BudgetTemplateCategoryItem> Categories { get; set; } = [];
}
