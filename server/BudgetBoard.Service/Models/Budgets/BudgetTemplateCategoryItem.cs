namespace BudgetBoard.Service.Models;

public class BudgetTemplateCategoryItem
{
    public string Name { get; set; } = string.Empty;
    public string CategoryType { get; set; } = TransactionCategoryTypes.Expense;
    public decimal Limit { get; set; }
    public bool RolloverEnabled { get; set; }
    public string? Icon { get; set; }
    public List<BudgetTemplateCategoryItem> Subcategories { get; set; } = [];
}
