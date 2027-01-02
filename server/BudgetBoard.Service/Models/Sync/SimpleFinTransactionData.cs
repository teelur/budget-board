using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class SimpleFinTransactionData : ISimpleFinTransactionData
{
    public string Id { get; init; } = string.Empty;
    public int Posted { get; init; }
    public string Amount { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;

    [JsonPropertyName("transacted_at")]
    public int TransactedAt { get; init; }
    public bool Pending { get; init; }
}
