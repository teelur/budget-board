namespace BudgetBoard.Service.Models;

public sealed record NotificationTransactionSummary(
    string Currency,
    int DecimalPlaces,
    IReadOnlyList<NotificationTransactionItem> Items,
    int OmittedCount
);
