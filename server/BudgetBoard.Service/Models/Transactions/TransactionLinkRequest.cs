namespace BudgetBoard.Service.Models;

public class TransactionLinkRequest : ITransactionLinkRequest
{
    public Guid TransactionID { get; set; } = Guid.Empty;
    public Guid LinkedTransactionID { get; set; } = Guid.Empty;
    public int DateWindowDays { get; set; } = 3;
}
