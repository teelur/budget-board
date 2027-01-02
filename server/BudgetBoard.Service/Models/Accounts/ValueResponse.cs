using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class ValueResponse() : IValueResponse
{
    public Guid ID { get; set; } = Guid.Empty;
    public decimal Amount { get; set; } = 0;
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    public Guid AssetID { get; set; } = Guid.Empty;

    public ValueResponse(Value value)
        : this()
    {
        ID = value.ID;
        Amount = value.Amount;
        Date = value.Date;
        AssetID = value.AssetID;
    }
}
