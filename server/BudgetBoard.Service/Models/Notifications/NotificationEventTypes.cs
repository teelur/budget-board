namespace BudgetBoard.Service.Models;

public static class NotificationEventTypes
{
    public const string SyncFailed = "sync_failed";

    public const string ImportFailed = "import_failed";

    public const string GoalReached = "goal_reached";

    public const string BudgetWarning = "budget_warning";

    public const string TransactionsAdded = "transactions_added";

    public const string TransactionsNeedCategorization = "transactions_need_categorization";

    public const string LargeTransactionsAdded = "large_transactions_added";

    public const string RecurringReminder = "recurring_reminder";

    public const string BackupFailed = "backup_failed";

    public const string AppUpdateAvailable = "app_update_available";

    public static readonly IReadOnlySet<string> All = new HashSet<string>
    {
        SyncFailed,
        ImportFailed,
        GoalReached,
        BudgetWarning,
        TransactionsAdded,
        TransactionsNeedCategorization,
        LargeTransactionsAdded,
        RecurringReminder,
        BackupFailed,
        AppUpdateAvailable,
    };
}
