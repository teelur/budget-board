namespace BudgetBoard.Service.Models;

public interface ITransactionLinkRequest
{
    Guid TransactionID { get; }
    Guid LinkedTransactionID { get; }
    int DateWindowDays { get; }
}
