using BudgetBoard.Database.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.Database.Data;

public class UserDataContext(DbContextOptions<UserDataContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public const string NormalizedEmailIndexName = "EmailIndex";

    public DbSet<ApplicationUser> ApplicationUsers { get; set; }
    public DbSet<AuthenticationAdminAuditEvent> AuthenticationAdminAuditEvents { get; set; }
    public DbSet<ConsumedExternalProvisioningNonce> ConsumedExternalProvisioningNonces { get; set; }
    public DbSet<Account> Accounts { get; set; }
    public DbSet<AccountType> AccountTypes { get; set; }
    public DbSet<Transaction> Transactions { get; set; }
    public DbSet<TransactionLink> TransactionLinks { get; set; }
    public DbSet<RecurringRule> RecurringRules { get; set; }
    public DbSet<RecurringRuleExclusion> RecurringRuleExclusions { get; set; }
    public DbSet<RecurringRuleSkip> RecurringRuleSkips { get; set; }
    public DbSet<Tag> Tags { get; set; }
    public DbSet<TransactionTag> TransactionTags { get; set; }
    public DbSet<Budget> Budgets { get; set; }
    public DbSet<Goal> Goals { get; set; }
    public DbSet<Balance> Balances { get; set; }
    public DbSet<Category> TransactionCategories { get; set; }
    public DbSet<CategoryIcon> TransactionCategoryIcons { get; set; }
    public DbSet<Institution> Institutions { get; set; }
    public DbSet<UserSettings> UserSettings { get; set; }
    public DbSet<AutomaticRule> AutomaticRules { get; set; }
    public DbSet<RuleParameterBase> RuleParameters { get; set; }
    public DbSet<RuleCondition> RuleConditions { get; set; }
    public DbSet<RuleAction> RuleActions { get; set; }
    public DbSet<Asset> Assets { get; set; }
    public DbSet<AssetType> AssetTypes { get; set; }
    public DbSet<Value> Values { get; set; }
    public DbSet<AutoCategorizerModel> AutoCategorizerModels { get; set; }
    public DbSet<WidgetSettings> WidgetSettings { get; set; }
    public DbSet<SimpleFinOrganization> SimpleFinOrganizations { get; set; }
    public DbSet<SimpleFinAccount> SimpleFinAccounts { get; set; }
    public DbSet<LunchFlowAccount> LunchFlowAccounts { get; set; }
    public DbSet<TransactionImportJob> TransactionImportJobs { get; set; }
    public DbSet<NotificationDestination> NotificationDestinations { get; set; }
    public DbSet<InboxNotification> InboxNotifications { get; set; }
    public DbSet<DisabledInboxEvent> DisabledInboxEvents { get; set; }
    public DbSet<AppUpdateNotificationState> AppUpdateNotificationStates { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(UserDataContext).Assembly);

        if (Database.IsNpgsql())
        {
            ApplyPostgresConfiguration(modelBuilder);
        }

        modelBuilder.UseIdentityColumns();
    }

    // Mapping that other providers cannot create.
    private static void ApplyPostgresConfiguration(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<RecurringRule>()
            .ToTable(table =>
                table.HasCheckConstraint(
                    "CK_RecurringRule_Cadence_IsObject",
                    "jsonb_typeof(\"Cadence\") = 'object'"
                )
            );
        modelBuilder
            .Entity<InboxNotification>()
            .Property(e => e.TransactionSummary)
            .HasColumnType("jsonb");
    }
}
