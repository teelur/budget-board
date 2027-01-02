namespace BudgetBoard.Service.Models;

public sealed record NotificationTransactionItem(
    DateOnly Date,
    string Merchant,
    string Category,
    decimal Amount,
    string DisplayDate,
    string DisplayAmount
);
