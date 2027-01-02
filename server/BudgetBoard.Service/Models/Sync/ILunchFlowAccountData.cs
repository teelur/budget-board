using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public interface ILunchFlowAccountData
{
    string ID { get; }
    string Name { get; }

    [JsonPropertyName("institution_name")]
    string InstitutionName { get; }

    [JsonPropertyName("institution_logo")]
    string InstitutionLogo { get; }
    string Provider { get; }
    string? Currency { get; }
    string? Status { get; }
}
