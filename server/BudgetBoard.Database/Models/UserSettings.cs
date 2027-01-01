namespace BudgetBoard.Database.Models;

public class UserSettings
{
    public Guid ID { get; set; } = Guid.NewGuid();

    /// <summary>
    /// ISO 4217 currency code.
    /// </summary>
    public string Currency { get; set; } = "USD";

    /// <summary>
    /// Number of decimal places used when displaying and entering monetary amounts.
    /// </summary>
    public int DecimalPlaces { get; set; } = 2;

    /// <summary>
    /// A SupportedLanguages value.
    /// </summary>
    public string Language { get; set; } = "default";

    public string DateFormat { get; set; } = "default";

    /// <summary>
    /// The percentage threshold for budget warnings.
    /// </summary>
    public int BudgetWarningThreshold { get; set; } = 80;

    public decimal? LargeTransactionThreshold { get; set; }

    public int RecurringReminderLeadTimeDays { get; set; } = 3;

    /// <summary>
    /// Number of months to look back for forced sync operations.
    /// </summary>
    public int ForceSyncLookbackMonths { get; set; } = 0;

    public bool DisableBuiltInTransactionCategories { get; set; } = false;

    public bool DisableBuiltInAccountTypes { get; set; } = false;

    public bool DisableBuiltInAssetTypes { get; set; } = false;

    public bool EnableAutoCategorizer { get; set; } = false;

    /// <summary>
    /// ID of the Postgres large object that holds the model.
    /// </summary>
    public long? AutoCategorizerModelOID { get; set; } = null;

    public DateOnly? AutoCategorizerLastTrained { get; set; } = null;

    /// <summary>
    /// Date of the oldest transaction used to train the model.
    /// </summary>
    public DateOnly? AutoCategorizerModelStartDate { get; set; } = null;

    /// <summary>
    /// Date of the newest transaction used to train the model.
    /// </summary>
    public DateOnly? AutoCategorizerModelEndDate { get; set; } = null;

    public int AutoCategorizerMinimumProbabilityPercentage { get; set; } = 70;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
