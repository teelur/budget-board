namespace BudgetBoard.Service.Models;

public interface IUserSettingsResponse
{
    string Currency { get; }
    int DecimalPlaces { get; }
    string Language { get; }
    string DateFormat { get; }
    int BudgetWarningThreshold { get; }
    decimal? LargeTransactionThreshold { get; }
    int RecurringReminderLeadTimeDays { get; }
    int ForceSyncLookbackMonths { get; }
    bool DisableBuiltInTransactionCategories { get; }
    bool DisableBuiltInAccountTypes { get; }
    bool DisableBuiltInAssetTypes { get; }
    bool EnableAutoCategorizer { get; set; }
    DateOnly? AutoCategorizerLastTrained { get; set; }
    DateOnly? AutoCategorizerModelStartDate { get; set; }
    DateOnly? AutoCategorizerModelEndDate { get; set; }
    int AutoCategorizerMinimumProbabilityPercentage { get; }
}
