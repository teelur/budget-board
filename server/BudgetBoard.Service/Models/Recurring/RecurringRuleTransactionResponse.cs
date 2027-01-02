using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class RecurringRuleTransactionResponse(Transaction transaction)
{
    public Guid ID { get; set; } = transaction.ID;
    public DateOnly Date { get; set; } = transaction.Date;
    public decimal Amount { get; set; } = transaction.Amount;
    public string? MerchantName { get; set; } = transaction.MerchantName;
}
