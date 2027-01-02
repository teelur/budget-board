namespace BudgetBoard.Service.Models;

public class TransactionImport
{
    public Guid? ID { get; set; } = null;
    public DateOnly? Date { get; set; } = null;
    public string? MerchantName { get; set; } = null;
    public string? Category { get; set; } = null;
    public decimal? Amount { get; set; } = null;
    public string? Notes { get; set; } = null;
    public string Account { get; set; } = string.Empty;
}
