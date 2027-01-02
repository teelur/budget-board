namespace BudgetBoard.Service.Models;

public interface IApplicationUserResponse
{
    Guid ID { get; }
    string? Username { get; }
    bool SimpleFinAccessToken { get; }
    bool LunchFlowApiKey { get; }
    DateTime LastSync { get; }
    bool TwoFactorEnabled { get; }
    bool HasOidcLogin { get; }
    bool HasLocalLogin { get; }
    bool IsSuperuser { get; }
}
