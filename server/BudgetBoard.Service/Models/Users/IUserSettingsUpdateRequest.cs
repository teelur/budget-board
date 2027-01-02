namespace BudgetBoard.Service.Models;

public interface IUserSettingsUpdateRequest
{
    public string? Currency { get; }
    public int? DecimalPlaces { get; }
    public string? Language { get; }
    public string? DateFormat { get; }
    public int? BudgetWarningThreshold { get; }
    public OptionalField<decimal?> LargeTransactionThreshold { get; }
    public int? RecurringReminderLeadTimeDays { get; }
    public int? ForceSyncLookbackMonths { get; }
    public bool? DisableBuiltInTransactionCategories { get; }
    public bool? DisableBuiltInAccountTypes { get; }
    public bool? DisableBuiltInAssetTypes { get; }
    public bool? EnableAutoCategorizer { get; }
    public int? AutoCategorizerMinimumProbabilityPercentage { get; }
}
