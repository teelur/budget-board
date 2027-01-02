namespace BudgetBoard.Service.Models;

public interface ISimpleFinOrganizationResponse
{
    public Guid ID { get; }
    public string? Domain { get; }
    public string SimpleFinUrl { get; }
    public string? Name { get; }
    public string? Url { get; }
    public string? SyncID { get; }
    IEnumerable<ISimpleFinAccountResponse> Accounts { get; }
}
