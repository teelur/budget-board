using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public sealed class RecurringCadence
{
    public int Version { get; set; }
    public string? Unit { get; set; }
    public int Interval { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Mode { get; set; }
}
