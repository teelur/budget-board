namespace BudgetBoard.Database.Models;

public enum TransactionImportJobStatus
{
    Pending,
    Running,
    Completed,
    CompletedWithErrors,
    Failed,
    Cancelled,
}
