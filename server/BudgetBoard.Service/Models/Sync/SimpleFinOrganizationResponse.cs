using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class SimpleFinOrganizationResponse(SimpleFinOrganization simpleFinOrganization)
    : ISimpleFinOrganizationResponse
{
    public Guid ID { get; init; } = simpleFinOrganization.ID;
    public string? Domain { get; init; } = simpleFinOrganization.Domain;
    public string SimpleFinUrl { get; init; } = simpleFinOrganization.SimpleFinUrl;
    public string? Name { get; init; } = simpleFinOrganization.Name;
    public string? Url { get; init; } = simpleFinOrganization.Url;
    public string? SyncID { get; init; } = simpleFinOrganization.SyncID;
    public IEnumerable<ISimpleFinAccountResponse> Accounts { get; init; } =
        simpleFinOrganization.Accounts.Select(a => new SimpleFinAccountResponse(a)).ToList();
}
