using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class ApplicationUserResponse(
    ApplicationUser user,
    bool hasOidcLogin = false,
    bool hasLocalLogin = false,
    bool isSuperuser = false
) : IApplicationUserResponse
{
    public Guid ID { get; set; } = user.Id;
    public string? Username { get; set; } = user.UserName;
    public bool SimpleFinAccessToken { get; set; } = user.SimpleFinAccessToken != string.Empty;
    public bool LunchFlowApiKey { get; set; } = user.LunchFlowApiKey != string.Empty;
    public DateTime LastSync { get; set; } = user.LastSync;
    public bool TwoFactorEnabled { get; set; } = user.TwoFactorEnabled;
    public bool HasOidcLogin { get; set; } = hasOidcLogin;
    public bool HasLocalLogin { get; set; } = hasLocalLogin;
    public bool IsSuperuser { get; set; } = isSuperuser;
}
