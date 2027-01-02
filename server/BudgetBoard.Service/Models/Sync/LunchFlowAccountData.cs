using System.Text.Json.Serialization;
using BudgetBoard.Service.Helpers;

namespace BudgetBoard.Service.Models;

public class LunchFlowAccountData : ILunchFlowAccountData
{
    [JsonConverter(typeof(NumberToStringConverter))]
    public string ID { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("institution_name")]
    public string InstitutionName { get; init; } = string.Empty;

    [JsonPropertyName("institution_logo")]
    public string InstitutionLogo { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string? Currency { get; init; } = null;
    public string? Status { get; init; } = null;
}
