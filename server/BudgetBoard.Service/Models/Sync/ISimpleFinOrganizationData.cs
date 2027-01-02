namespace BudgetBoard.Service.Models;

public interface ISimpleFinOrganizationData
{
    string? Domain { get; }
    string SimpleFinUrl { get; }
    string? Name { get; }
    string? Url { get; }
    string? SyncID { get; }
}
