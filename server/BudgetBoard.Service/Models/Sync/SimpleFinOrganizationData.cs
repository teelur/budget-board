using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class SimpleFinOrganizationData : ISimpleFinOrganizationData
{
    public string? Domain { get; init; } = null;

    [JsonPropertyName("sfin-url")]
    public string SimpleFinUrl { get; init; } = string.Empty;
    public string? Name { get; init; } = null;
    public string? Url { get; init; } = null;

    [JsonPropertyName("id")]
    public string? SyncID { get; init; } = null;
}
