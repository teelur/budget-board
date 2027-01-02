using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class BalanceResponse : IBalanceResponse
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public decimal Amount { get; set; } = 0;
    public DateOnly Date { get; set; } = DateOnly.MinValue;
    public Guid AccountID { get; set; } = Guid.NewGuid();

    public BalanceResponse(Balance balance)
    {
        ID = balance.ID;
        Amount = balance.Amount;
        Date = balance.Date;
        AccountID = balance.AccountID;
    }
}
