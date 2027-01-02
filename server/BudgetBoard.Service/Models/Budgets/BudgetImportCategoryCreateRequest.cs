namespace BudgetBoard.Service.Models;

public class BudgetImportCategoryCreateRequest
{
    public string Name { get; set; } = string.Empty;
    public string? Parent { get; set; }
    public string CategoryType { get; set; } = TransactionCategoryTypes.Expense;
    public string? Icon { get; set; }
}
