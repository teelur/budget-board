using Microsoft.AspNetCore.Identity;

namespace BudgetBoard.Database.Models;

public class ApplicationUser : IdentityUser<Guid>
{
    /// <summary>
    /// Indicates that the user must replace a temporary or administrator-issued password before using the application.
    /// </summary>
    public bool MustChangePassword { get; set; }

    public bool IsDisabled { get; set; }

    public string SimpleFinAccessToken { get; set; } = string.Empty;

    public string LunchFlowApiKey { get; set; } = string.Empty;

    public DateTime LastSync { get; set; } = DateTime.MinValue;

    /// <summary>
    /// The local date for which a recurring reminder notification was last claimed.
    /// </summary>
    public DateOnly? LastRecurringReminderDate { get; set; }

    /// <summary>
    /// The latest due date that recurring reminder notifications have covered.
    /// </summary>
    public DateOnly? RecurringRemindersCoveredThrough { get; set; }

    public ICollection<Account> Accounts { get; set; } = [];

    public ICollection<Budget> Budgets { get; set; } = [];

    public ICollection<Goal> Goals { get; set; } = [];

    public ICollection<Category> TransactionCategories { get; set; } = [];

    public ICollection<CategoryIcon> TransactionCategoryIcons { get; set; } = [];

    public ICollection<Tag> Tags { get; set; } = [];

    public ICollection<AccountType> AccountTypes { get; set; } = [];

    public ICollection<AssetType> AssetTypes { get; set; } = [];

    public ICollection<Institution> Institutions { get; set; } = [];

    public UserSettings? UserSettings { get; set; } = null;

    public ICollection<AutomaticRule> AutomaticRules { get; set; } = [];

    public ICollection<RecurringRule> RecurringRules { get; set; } = [];

    public ICollection<Asset> Assets { get; set; } = [];

    public ICollection<WidgetSettings> WidgetSettings { get; set; } = [];

    public ICollection<SimpleFinOrganization> SimpleFinOrganizations { get; set; } = [];

    public ICollection<SimpleFinAccount> SimpleFinAccounts { get; set; } = [];

    public ICollection<LunchFlowAccount> LunchFlowAccounts { get; set; } = [];
}
