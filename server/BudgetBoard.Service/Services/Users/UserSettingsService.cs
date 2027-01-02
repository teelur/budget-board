using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public class UserSettingsService(
    ILogger<IUserSettingsService> logger,
    UserDataContext userDataContext,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer,
    ITransactionCategoryService transactionCategoryService,
    IAccountTypeService accountTypeService,
    IAssetTypeService assetTypeService
) : IUserSettingsService
{
    /// <inheritdoc />
    public async Task<IUserSettingsResponse> ReadUserSettingsAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        // Ensure that the user has settings initialized
        if (userData.UserSettings == null)
        {
            var userSettings = new UserSettings { UserID = userData.Id };

            userData.UserSettings = userSettings;

            userDataContext.UserSettings.Add(userSettings);
            await userDataContext.SaveChangesAsync();
        }

        return new UserSettingsResponse(userData.UserSettings);
    }

    /// <inheritdoc />
    public async Task UpdateUserSettingsAsync(Guid userGuid, IUserSettingsUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        var userSettings = userData.UserSettings;
        if (userSettings == null)
        {
            throw Rejected("UserSettingsNotFoundLog", "UserSettingsNotFoundError");
        }

        UpdateCurrency(userSettings, request);
        UpdateDecimalPlaces(userSettings, request);
        UpdateLanguage(userSettings, request);
        UpdateDateFormat(userSettings, request);
        UpdateBudgetWarningThreshold(userSettings, request);
        UpdateLargeTransactionThreshold(userSettings, request);
        UpdateRecurringReminderLeadTimeDays(userSettings, request);
        UpdateForceSyncLookbackMonths(userSettings, request);
        await UpdateDisableBuiltInTransactionCategoriesAsync(userData, userSettings, request);
        await UpdateDisableBuiltInAccountTypesAsync(userData, userSettings, request);
        await UpdateDisableBuiltInAssetTypesAsync(userData, userSettings, request);
        UpdateEnableAutoCategorizer(userSettings, request);
        UpdateAutoCategorizerMinimumProbabilityPercentage(userSettings, request);

        await userDataContext.SaveChangesAsync();
    }

    private void UpdateCurrency(UserSettings userSettings, IUserSettingsUpdateRequest request)
    {
        if (
            string.IsNullOrEmpty(request.Currency)
            || request.Currency.Equals(userSettings.Currency, StringComparison.OrdinalIgnoreCase)
        )
        {
            return;
        }

        var isValidCurrency = LocalizationHelpers.CurrencyCodes.Contains(request.Currency);
        if (!isValidCurrency)
        {
            throw Rejected("InvalidCurrencyCodeLog", "InvalidCurrencyCodeError");
        }

        userSettings.Currency = request.Currency;
    }

    private void UpdateDecimalPlaces(UserSettings userSettings, IUserSettingsUpdateRequest request)
    {
        if (
            !request.DecimalPlaces.HasValue
            || userSettings.DecimalPlaces == request.DecimalPlaces.Value
        )
        {
            return;
        }

        if (request.DecimalPlaces.Value < 0 || request.DecimalPlaces.Value > 3)
        {
            throw Rejected("InvalidDecimalPlacesLog", "InvalidDecimalPlacesError");
        }

        userSettings.DecimalPlaces = request.DecimalPlaces.Value;
    }

    private void UpdateLanguage(UserSettings userSettings, IUserSettingsUpdateRequest request)
    {
        if (
            string.IsNullOrEmpty(request.Language)
            || request.Language.Equals(userSettings.Language, StringComparison.OrdinalIgnoreCase)
        )
        {
            return;
        }

        var isValidLanguage = SupportedLanguages.AllUserLanguageOptions.Contains(
            request.Language.ToLowerInvariant()
        );
        if (!isValidLanguage)
        {
            throw Rejected("InvalidLanguageCodeLog", "InvalidLanguageCodeError");
        }

        userSettings.Language = request.Language.ToLowerInvariant();
    }

    private void UpdateDateFormat(UserSettings userSettings, IUserSettingsUpdateRequest request)
    {
        if (
            string.IsNullOrEmpty(request.DateFormat)
            || request.DateFormat.Equals(
                userSettings.DateFormat,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return;
        }

        var isValidDateFormat = LocalizationHelpers.IsValidDateFormat(request.DateFormat);
        if (!isValidDateFormat)
        {
            throw Rejected("InvalidDateFormatLog", "InvalidDateFormatError");
        }

        userSettings.DateFormat = request.DateFormat;
    }

    private void UpdateBudgetWarningThreshold(
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (
            !request.BudgetWarningThreshold.HasValue
            || userSettings.BudgetWarningThreshold == request.BudgetWarningThreshold.Value
        )
        {
            return;
        }

        if (request.BudgetWarningThreshold.Value < 0 || request.BudgetWarningThreshold.Value > 100)
        {
            throw Rejected(
                "InvalidBudgetWarningThresholdLog",
                "InvalidBudgetWarningThresholdError"
            );
        }

        userSettings.BudgetWarningThreshold = request.BudgetWarningThreshold.Value;
    }

    private void UpdateLargeTransactionThreshold(
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (!request.LargeTransactionThreshold.IsSpecified)
        {
            return;
        }

        var threshold = request.LargeTransactionThreshold.Value;
        if (threshold.HasValue && threshold.Value <= 0)
        {
            throw Rejected(
                "InvalidLargeTransactionThresholdLog",
                "InvalidLargeTransactionThresholdError"
            );
        }

        userSettings.LargeTransactionThreshold = threshold;
    }

    private void UpdateRecurringReminderLeadTimeDays(
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (!request.RecurringReminderLeadTimeDays.HasValue)
        {
            return;
        }

        if (
            request.RecurringReminderLeadTimeDays.Value < 1
            || request.RecurringReminderLeadTimeDays.Value > 365
        )
        {
            throw Rejected(
                "InvalidRecurringReminderLeadTimeDaysLog",
                "InvalidRecurringReminderLeadTimeDaysError"
            );
        }

        userSettings.RecurringReminderLeadTimeDays = request.RecurringReminderLeadTimeDays.Value;
    }

    private void UpdateForceSyncLookbackMonths(
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (
            !request.ForceSyncLookbackMonths.HasValue
            || userSettings.ForceSyncLookbackMonths == request.ForceSyncLookbackMonths.Value
        )
        {
            return;
        }

        if (request.ForceSyncLookbackMonths.Value < 0 || request.ForceSyncLookbackMonths.Value > 12)
        {
            throw Rejected(
                "InvalidForceSyncLookbackMonthsLog",
                "InvalidForceSyncLookbackMonthsError"
            );
        }
        userSettings.ForceSyncLookbackMonths = request.ForceSyncLookbackMonths.Value;
    }

    private async Task UpdateDisableBuiltInTransactionCategoriesAsync(
        ApplicationUser userData,
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (
            !request.DisableBuiltInTransactionCategories.HasValue
            || userSettings.DisableBuiltInTransactionCategories
                == request.DisableBuiltInTransactionCategories.Value
        )
        {
            return;
        }

        if (request.DisableBuiltInTransactionCategories.Value)
        {
            await transactionCategoryService.ClearBuiltInTransactionCategoryReferencesAsync(
                userData.Id
            );
        }

        userSettings.DisableBuiltInTransactionCategories = request
            .DisableBuiltInTransactionCategories
            .Value;
    }

    private async Task UpdateDisableBuiltInAccountTypesAsync(
        ApplicationUser userData,
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (
            !request.DisableBuiltInAccountTypes.HasValue
            || userSettings.DisableBuiltInAccountTypes == request.DisableBuiltInAccountTypes.Value
        )
        {
            return;
        }

        var builtInTypeValues = new HashSet<string>(
            AccountTypeConstants.DefaultAccountTypes.Select(at => at.Value),
            StringComparer.OrdinalIgnoreCase
        );
        if (request.DisableBuiltInAccountTypes.Value)
        {
            await accountTypeService.ClearBuiltInAccountTypeReferencesAsync(userData.Id);
        }
        else
        {
            var hasConflictingCustomAccountTypes = userData.AccountTypes.Any(cat =>
                builtInTypeValues.Contains(cat.Value.ToLowerInvariant())
            );
            if (hasConflictingCustomAccountTypes)
            {
                throw Rejected(
                    "EnableBuiltInAccountTypesConflictLog",
                    "EnableBuiltInAccountTypesConflictError"
                );
            }
        }

        userSettings.DisableBuiltInAccountTypes = request.DisableBuiltInAccountTypes.Value;
    }

    private async Task UpdateDisableBuiltInAssetTypesAsync(
        ApplicationUser userData,
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (
            !request.DisableBuiltInAssetTypes.HasValue
            || userSettings.DisableBuiltInAssetTypes == request.DisableBuiltInAssetTypes.Value
        )
        {
            return;
        }

        var builtInTypeValues = new HashSet<string>(
            AssetTypeConstants.DefaultAssetTypes.Select(at => at.Value),
            StringComparer.OrdinalIgnoreCase
        );
        if (request.DisableBuiltInAssetTypes.Value)
        {
            await assetTypeService.ClearBuiltInAssetTypeReferencesAsync(userData.Id);
        }
        else
        {
            // Built-in types cannot be re-enabled if the user has custom asset types that conflict with the built-in types.
            var hasConflictingCustomAssetTypes = userData.AssetTypes.Any(at =>
                builtInTypeValues.Contains(at.Value.ToLowerInvariant())
            );
            if (hasConflictingCustomAssetTypes)
            {
                throw Rejected(
                    "EnableBuiltInAssetTypesConflictLog",
                    "EnableBuiltInAssetTypesConflictError"
                );
            }
        }

        userSettings.DisableBuiltInAssetTypes = request.DisableBuiltInAssetTypes.Value;
    }

    private void UpdateEnableAutoCategorizer(
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (
            !request.EnableAutoCategorizer.HasValue
            || userSettings.EnableAutoCategorizer == request.EnableAutoCategorizer.Value
        )
        {
            return;
        }

        // We can only enable auto categorizer if we trained it
        if (request.EnableAutoCategorizer.Value && userSettings.AutoCategorizerLastTrained == null)
        {
            throw Rejected("AutoCategorizerNotTrainedLog", "AutoCategorizerNotTrained");
        }
        userSettings.EnableAutoCategorizer = request.EnableAutoCategorizer.Value;
    }

    private void UpdateAutoCategorizerMinimumProbabilityPercentage(
        UserSettings userSettings,
        IUserSettingsUpdateRequest request
    )
    {
        if (
            !request.AutoCategorizerMinimumProbabilityPercentage.HasValue
            || userSettings.AutoCategorizerMinimumProbabilityPercentage
                == request.AutoCategorizerMinimumProbabilityPercentage.Value
        )
        {
            return;
        }

        if (
            request.AutoCategorizerMinimumProbabilityPercentage.Value < 0
            || request.AutoCategorizerMinimumProbabilityPercentage.Value > 100
        )
        {
            throw Rejected(
                "InvalidAutoCategorizerMinimumProbabilityPercentageLog",
                "InvalidAutoCategorizerMinimumProbabilityPercentageError"
            );
        }
        userSettings.AutoCategorizerMinimumProbabilityPercentage = request
            .AutoCategorizerMinimumProbabilityPercentage
            .Value;
    }

    private BudgetBoardServiceException Rejected(string logKey, string errorKey)
    {
        logger.LogError("{LogMessage}", logLocalizer[logKey]);
        return new BudgetBoardServiceException(responseLocalizer[errorKey]);
    }

    private async Task<ApplicationUser> GetCurrentUserAsync(Guid id)
    {
        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
                users
                    .Include(u => u.UserSettings)
                    .Include(u => u.Accounts)
                    .Include(u => u.AccountTypes)
                    .Include(u => u.Assets)
                    .Include(u => u.AssetTypes)
        );
    }
}
