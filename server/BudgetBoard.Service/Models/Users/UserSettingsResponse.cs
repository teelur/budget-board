using System.Text.Json.Serialization;
using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class UserSettingsResponse : IUserSettingsResponse
{
    public string Currency { get; set; }
    public int DecimalPlaces { get; set; }
    public string Language { get; set; }
    public string DateFormat { get; set; }
    public int BudgetWarningThreshold { get; set; }
    public decimal? LargeTransactionThreshold { get; set; }
    public int RecurringReminderLeadTimeDays { get; set; }
    public int ForceSyncLookbackMonths { get; set; }
    public bool DisableBuiltInTransactionCategories { get; set; }
    public bool DisableBuiltInAccountTypes { get; set; }
    public bool DisableBuiltInAssetTypes { get; set; }
    public bool EnableAutoCategorizer { get; set; }
    public DateOnly? AutoCategorizerLastTrained { get; set; }
    public DateOnly? AutoCategorizerModelStartDate { get; set; }
    public DateOnly? AutoCategorizerModelEndDate { get; set; }
    public int AutoCategorizerMinimumProbabilityPercentage { get; set; }

    [JsonConstructor]
    public UserSettingsResponse()
    {
        Currency = "USD";
        DecimalPlaces = 2;
        Language = "default";
        DateFormat = "default";
        BudgetWarningThreshold = 80;
        LargeTransactionThreshold = null;
        RecurringReminderLeadTimeDays = 3;
        ForceSyncLookbackMonths = 0;
        DisableBuiltInTransactionCategories = false;
        DisableBuiltInAccountTypes = false;
        DisableBuiltInAssetTypes = false;
        EnableAutoCategorizer = false;
        AutoCategorizerMinimumProbabilityPercentage = 70;
    }

    public UserSettingsResponse(UserSettings userSettings)
    {
        Currency = userSettings.Currency.ToString();
        DecimalPlaces = userSettings.DecimalPlaces;
        Language = userSettings.Language.ToString();
        DateFormat = userSettings.DateFormat.ToString();
        BudgetWarningThreshold = userSettings.BudgetWarningThreshold;
        LargeTransactionThreshold = userSettings.LargeTransactionThreshold;
        RecurringReminderLeadTimeDays = userSettings.RecurringReminderLeadTimeDays;
        ForceSyncLookbackMonths = userSettings.ForceSyncLookbackMonths;
        DisableBuiltInTransactionCategories = userSettings.DisableBuiltInTransactionCategories;
        DisableBuiltInAccountTypes = userSettings.DisableBuiltInAccountTypes;
        DisableBuiltInAssetTypes = userSettings.DisableBuiltInAssetTypes;
        EnableAutoCategorizer = userSettings.EnableAutoCategorizer;
        AutoCategorizerLastTrained = userSettings.AutoCategorizerLastTrained;
        AutoCategorizerModelStartDate = userSettings.AutoCategorizerModelStartDate;
        AutoCategorizerModelEndDate = userSettings.AutoCategorizerModelEndDate;
        AutoCategorizerMinimumProbabilityPercentage =
            userSettings.AutoCategorizerMinimumProbabilityPercentage;
    }
}
