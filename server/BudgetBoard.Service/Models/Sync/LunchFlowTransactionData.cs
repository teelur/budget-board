using System.Text.Json.Serialization;
using BudgetBoard.Service.Helpers;

namespace BudgetBoard.Service.Models;

public class LunchFlowTransactionData : ILunchFlowTransactionData
{
    [JsonConverter(typeof(NumberToStringConverter))]
    public string ID { get; init; } = string.Empty;

    [JsonConverter(typeof(NumberToStringConverter))]
    public string AccountID { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    public string Currency { get; init; } = string.Empty;
    public string Date { get; init; } = string.Empty;
    public string? Merchant { get; init; } = null;
    public string? Description { get; init; } = null;
    public bool? IsPending { get; init; } = null;
}
