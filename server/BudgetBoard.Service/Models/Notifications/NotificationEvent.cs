namespace BudgetBoard.Service.Models;

public sealed record NotificationEvent(
    Guid UserId,
    string Type,
    string Message,
    string? FinancialDetails = null,
    NotificationTransactionSummary? TransactionSummary = null,
    string? Link = null
);
