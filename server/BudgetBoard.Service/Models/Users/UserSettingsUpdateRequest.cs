using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

[method: JsonConstructor]
public class UserSettingsUpdateRequest() : IUserSettingsUpdateRequest
{
    public string? Currency { get; set; } = null;
    public int? DecimalPlaces { get; set; } = null;
    public string? Language { get; set; } = null;
    public string? DateFormat { get; set; } = null;
    public int? BudgetWarningThreshold { get; set; } = null;
    public OptionalField<decimal?> LargeTransactionThreshold { get; set; } =
        new OptionalField<decimal?>();
    public int? RecurringReminderLeadTimeDays { get; set; } = null;
    public int? ForceSyncLookbackMonths { get; set; } = null;
    public bool? DisableBuiltInTransactionCategories { get; set; } = null;
    public bool? DisableBuiltInAccountTypes { get; set; } = null;
    public bool? DisableBuiltInAssetTypes { get; set; } = null;
    public bool? EnableAutoCategorizer { get; set; } = null;
    public int? AutoCategorizerMinimumProbabilityPercentage { get; set; } = null;
}
