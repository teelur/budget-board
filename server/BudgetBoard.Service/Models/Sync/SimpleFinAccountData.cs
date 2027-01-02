using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class SimpleFinAccountData : ISimpleFinAccountData
{
    public SimpleFinOrganizationData Org { get; init; } = new();
    ISimpleFinOrganizationData ISimpleFinAccountData.Org => Org;
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Currency { get; init; } = string.Empty;
    public string Balance { get; init; } = string.Empty;

    [JsonPropertyName("available-balance")]
    public string? AvailableBalance { get; init; }

    [JsonPropertyName("balance-date")]
    public int BalanceDate { get; init; }
    public IEnumerable<SimpleFinTransactionData> Transactions { get; init; } = [];
    IEnumerable<ISimpleFinTransactionData> ISimpleFinAccountData.Transactions => Transactions;
}
