using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class BudgetUpdateRequest : IBudgetUpdateRequest
{
    public Guid ID { get; set; }
    public decimal Limit { get; set; }
    public DateOnly? RolloverStartMonth { get; set; }
    public bool? AutoUpdateLimit { get; set; }

    [JsonConstructor]
    public BudgetUpdateRequest()
    {
        ID = Guid.NewGuid();
        Limit = 0;
        RolloverStartMonth = null;
        AutoUpdateLimit = null;
    }
}
