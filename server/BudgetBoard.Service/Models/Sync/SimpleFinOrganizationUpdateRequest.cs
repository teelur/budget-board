namespace BudgetBoard.Service.Models;

public class SimpleFinOrganizationUpdateRequest : ISimpleFinOrganizationUpdateRequest
{
    public Guid ID { get; init; } = Guid.NewGuid();
    public string? Domain { get; init; } = null;
    public string SimpleFinUrl { get; init; } = string.Empty;
    public string? Name { get; init; } = null;
    public string? Url { get; init; } = null;
    public string? SyncID { get; init; } = null;
}
