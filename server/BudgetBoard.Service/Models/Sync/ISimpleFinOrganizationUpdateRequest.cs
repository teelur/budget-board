namespace BudgetBoard.Service.Models;

public interface ISimpleFinOrganizationUpdateRequest
{
    public Guid ID { get; }
    public string? Domain { get; }
    public string SimpleFinUrl { get; }
    public string? Name { get; }
    public string? Url { get; }
    public string? SyncID { get; }
}
