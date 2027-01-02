using Bogus;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class UserSettingsServiceTests
{
    private readonly Faker<UserSettingsUpdateRequest> _userSettingsUpdateRequestFaker =
        new Faker<UserSettingsUpdateRequest>().RuleFor(
            u => u.Currency,
            f => f.PickRandom(LocalizationHelpers.CurrencyCodes)
        );

    private static UserSettingsService CreateUserSettingsService(TestHelper helper) =>
        new(
            Mock.Of<ILogger<IUserSettingsService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            new TransactionCategoryService(
                Mock.Of<ILogger<ITransactionCategoryService>>(),
                helper.UserDataContext,
                TestHelper.CreateMockLocalizer<ResponseStrings>(),
                TestHelper.CreateMockLocalizer<LogStrings>()
            ),
            new AccountTypeService(
                Mock.Of<ILogger<IAccountTypeService>>(),
                helper.UserDataContext,
                TestHelper.CreateMockLocalizer<ResponseStrings>(),
                TestHelper.CreateMockLocalizer<LogStrings>()
            ),
            new AssetTypeService(
                Mock.Of<ILogger<IAssetTypeService>>(),
                helper.UserDataContext,
                TestHelper.CreateMockLocalizer<ResponseStrings>(),
                TestHelper.CreateMockLocalizer<LogStrings>()
            )
        );

    #region ReadUserSettingsAsync
    [Fact]
    public async Task ReadUserSettingsAsync_WhenValidData_ReturnsUserSettings()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        var userSettingsFaker = new UserSettingsFaker(helper.demoUser.Id);
        var userSettings = userSettingsFaker.Generate();

        helper.UserDataContext.UserSettings.Add(userSettings);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await userSettingsService.ReadUserSettingsAsync(helper.demoUser.Id);

        // Assert
        result.Should().BeOfType<UserSettingsResponse>();
        result.Should().BeEquivalentTo(new UserSettingsResponse(userSettings));
    }

    [Fact]
    public async Task ReadUserSettingsAsync_WhenUserNotFound_ThrowsInvalidUserError()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        // Act
        var readUserSettingsAct = async () =>
            await userSettingsService.ReadUserSettingsAsync(Guid.NewGuid());

        // Assert
        await readUserSettingsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidUserError");
    }

    [Fact]
    public async Task ReadUserSettingsAsync_WhenNoSettings_ShouldCreateDefault()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = null;
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await userSettingsService.ReadUserSettingsAsync(helper.demoUser.Id);

        // Assert
        result.Should().BeOfType<UserSettingsResponse>();
        result.Should().BeEquivalentTo(new UserSettingsResponse());
    }
    #endregion

    #region UpdateUserSettingsAsync
    [Fact]
    public async Task UpdateUserSettingsAsync_WhenValidData_UpdatesUserSettings()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var userSettingsUpdateRequest = new UserSettingsUpdateRequest
        {
            Currency = "GBP",
            DecimalPlaces = 3,
            Language = "en-US",
            DateFormat = "MM/DD/YYYY",
            BudgetWarningThreshold = 50,
            LargeTransactionThreshold = new OptionalField<decimal?>(250),
            RecurringReminderLeadTimeDays = 5,
            ForceSyncLookbackMonths = 6,
            DisableBuiltInTransactionCategories = true,
            DisableBuiltInAccountTypes = false,
            DisableBuiltInAssetTypes = false,
            AutoCategorizerMinimumProbabilityPercentage = 80,
        };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(
            helper.demoUser.Id,
            userSettingsUpdateRequest
        );

        // Assert
        var settings = helper.demoUser.UserSettings;
        settings.Currency.Should().Be(userSettingsUpdateRequest.Currency);
        settings.DecimalPlaces.Should().Be(userSettingsUpdateRequest.DecimalPlaces);
        settings.Language.Should().Be(userSettingsUpdateRequest.Language.ToLower());
        settings.DateFormat.Should().Be(userSettingsUpdateRequest.DateFormat);
        settings
            .BudgetWarningThreshold.Should()
            .Be(userSettingsUpdateRequest.BudgetWarningThreshold);
        settings.LargeTransactionThreshold.Should().Be(250);
        settings.RecurringReminderLeadTimeDays.Should().Be(5);
        settings
            .ForceSyncLookbackMonths.Should()
            .Be(userSettingsUpdateRequest.ForceSyncLookbackMonths);
        settings
            .DisableBuiltInTransactionCategories.Should()
            .Be((bool)userSettingsUpdateRequest.DisableBuiltInTransactionCategories);
        settings
            .DisableBuiltInAccountTypes.Should()
            .Be((bool)userSettingsUpdateRequest.DisableBuiltInAccountTypes);
        settings
            .DisableBuiltInAssetTypes.Should()
            .Be((bool)userSettingsUpdateRequest.DisableBuiltInAssetTypes);
        settings
            .AutoCategorizerMinimumProbabilityPercentage.Should()
            .Be(userSettingsUpdateRequest.AutoCategorizerMinimumProbabilityPercentage);
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenLargeTransactionThresholdIsCleared_DisablesLargeTransactionAlerts()
    {
        var helper = new TestHelper();
        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            LargeTransactionThreshold = 250,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        await helper.UserDataContext.SaveChangesAsync();
        var userSettingsService = CreateUserSettingsService(helper);

        await userSettingsService.UpdateUserSettingsAsync(
            helper.demoUser.Id,
            new UserSettingsUpdateRequest
            {
                LargeTransactionThreshold = new OptionalField<decimal?>(null),
            }
        );

        helper.demoUser.UserSettings.LargeTransactionThreshold.Should().BeNull();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInTransactionCategories_WhenTransactionsUseBuiltInCategories_ClearsMatchingFields()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        var transactionFaker = new TransactionFaker([account.ID]);
        var builtInCategory = TransactionCategoriesConstants
            .DefaultTransactionCategories.First(tc => string.IsNullOrEmpty(tc.Parent))
            .Value;
        var builtInSubcategory = TransactionCategoriesConstants
            .DefaultTransactionCategories.First(tc => !string.IsNullOrEmpty(tc.Parent))
            .Value;

        var categoryTransaction = transactionFaker.Generate();
        categoryTransaction.Category = builtInCategory.ToUpperInvariant();
        categoryTransaction.Subcategory = "Custom Subcategory";

        var subcategoryTransaction = transactionFaker.Generate();
        subcategoryTransaction.Category = "Custom Category";
        subcategoryTransaction.Subcategory = builtInSubcategory.ToLowerInvariant();
        subcategoryTransaction.Deleted = DateTime.UtcNow;

        var customTransaction = transactionFaker.Generate();
        customTransaction.Category = "Custom Category";
        customTransaction.Subcategory = "Custom Subcategory";

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.AddRange(
            categoryTransaction,
            subcategoryTransaction,
            customTransaction
        );
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInTransactionCategories = true };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        categoryTransaction.Category.Should().BeNull();
        categoryTransaction.Subcategory.Should().BeNull();
        subcategoryTransaction.Category.Should().BeNull();
        subcategoryTransaction.Subcategory.Should().BeNull();
        customTransaction.Category.Should().Be("Custom Category");
        customTransaction.Subcategory.Should().Be("Custom Subcategory");
        helper.demoUser.UserSettings.DisableBuiltInTransactionCategories.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenUserSettingsNotFound_ThrowsUserSettingsNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        var userSettingsUpdateRequest = _userSettingsUpdateRequestFaker.Generate();
        helper.demoUser.UserSettings = null;

        // Act
        var updateUserSettingsAct = async () =>
            await userSettingsService.UpdateUserSettingsAsync(
                helper.demoUser.Id,
                userSettingsUpdateRequest
            );

        // Assert
        await updateUserSettingsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("UserSettingsNotFoundError");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenInvalidCurrency_ThrowsInvalidCurrencyCodeError()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var userSettingsUpdateRequest = _userSettingsUpdateRequestFaker.Generate();
        userSettingsUpdateRequest.Currency = "INVALID";

        // Act
        var updateUserSettingsAct = async () =>
            await userSettingsService.UpdateUserSettingsAsync(
                helper.demoUser.Id,
                userSettingsUpdateRequest
            );

        // Assert
        await updateUserSettingsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidCurrencyCodeError");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public async Task UpdateUserSettingsAsync_WhenInvalidDecimalPlaces_ThrowsInvalidDecimalPlacesError(
        int invalidDecimalPlaces
    )
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DecimalPlaces = invalidDecimalPlaces };

        // Act
        var updateUserSettingsAct = async () =>
            await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        await updateUserSettingsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidDecimalPlacesError");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task UpdateUserSettingsAsync_WhenValidDecimalPlaces_UpdatesUserSettings(
        int decimalPlaces
    )
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DecimalPlaces = decimalPlaces };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.DecimalPlaces.Should().Be(decimalPlaces);
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenCurrencySameAsCurrent_DoesNotUpdate()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            Currency = "USD",
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { Currency = "USD" };

        // Act — same value, should be a no-op (no error, no change)
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.Currency.Should().Be("USD");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenInvalidLanguage_ThrowsInvalidLanguageCodeError()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var userSettingsUpdateRequest = _userSettingsUpdateRequestFaker.Generate();
        userSettingsUpdateRequest.Language = "INVALID";

        // Act
        var updateUserSettingsAct = async () =>
            await userSettingsService.UpdateUserSettingsAsync(
                helper.demoUser.Id,
                userSettingsUpdateRequest
            );

        // Assert
        await updateUserSettingsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidLanguageCodeError");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenBrazilianPortugueseLanguage_UpdatesUserSettings()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var userSettingsUpdateRequest = new UserSettingsUpdateRequest { Language = "pt-BR" };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(
            helper.demoUser.Id,
            userSettingsUpdateRequest
        );

        // Assert
        helper.demoUser.UserSettings.Language.Should().Be("pt-br");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenInvalidDateFormat_ThrowsInvalidDateFormatError()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var userSettingsUpdateRequest = _userSettingsUpdateRequestFaker.Generate();
        userSettingsUpdateRequest.DateFormat = "INVALID/FORMAT";

        // Act
        var updateUserSettingsAct = async () =>
            await userSettingsService.UpdateUserSettingsAsync(
                helper.demoUser.Id,
                userSettingsUpdateRequest
            );

        // Assert
        await updateUserSettingsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidDateFormatError");
    }

    [Theory]
    [InlineData(-10)]
    [InlineData(150)]
    public async Task UpdateUserSettingsAsync_WhenInvalidBudgetWarningThreshold_ThrowsInvalidBudgetWarningThresholdError(
        int invalidThreshold
    )
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var userSettingsUpdateRequest = _userSettingsUpdateRequestFaker.Generate();
        userSettingsUpdateRequest.BudgetWarningThreshold = invalidThreshold;

        // Act
        var updateUserSettingsAct = async () =>
            await userSettingsService.UpdateUserSettingsAsync(
                helper.demoUser.Id,
                userSettingsUpdateRequest
            );

        // Assert
        await updateUserSettingsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidBudgetWarningThresholdError");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenInvalidForceSyncLookbackMonths_ThrowsInvalidForceSyncLookbackMonthsError()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var userSettingsUpdateRequest = _userSettingsUpdateRequestFaker.Generate();
        userSettingsUpdateRequest.ForceSyncLookbackMonths = -5;

        // Act
        var updateUserSettingsAct = async () =>
            await userSettingsService.UpdateUserSettingsAsync(
                helper.demoUser.Id,
                userSettingsUpdateRequest
            );

        // Assert
        await updateUserSettingsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidForceSyncLookbackMonthsError");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAccountTypes_WhenAccountUsesBuiltInType_ClearsAccountType()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Type = "CHECKING";
        account.Deleted = DateTime.UtcNow;

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAccountTypes = true };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        account.Type.Should().BeEmpty();
        helper.demoUser.UserSettings.DisableBuiltInAccountTypes.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAccountTypes_WhenCustomTypeHasBuiltInParent_ClearsParent()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var accountTypeFaker = new AccountTypeFaker(helper.demoUser.Id);
        var customAccountType = accountTypeFaker.Generate();
        customAccountType.Parent = "DEPOSITORY";
        helper.UserDataContext.AccountTypes.Add(customAccountType);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAccountTypes = true };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        customAccountType.Parent.Should().BeEmpty();
        helper.demoUser.UserSettings.DisableBuiltInAccountTypes.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAccountTypes_WhenNoBuiltInTypesInUse_Succeeds()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Type = "CustomNonBuiltInType";
        helper.UserDataContext.Accounts.Add(account);

        var accountTypeFaker = new AccountTypeFaker(helper.demoUser.Id);
        var customAccountType = accountTypeFaker.Generate();
        customAccountType.Parent = "CustomNonBuiltInParent";
        helper.UserDataContext.AccountTypes.Add(customAccountType);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAccountTypes = true };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.DisableBuiltInAccountTypes.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_EnableBuiltInAccountTypes_WhenConflictingCustomType_ThrowsError()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAccountTypes = true,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var accountTypeFaker = new AccountTypeFaker(helper.demoUser.Id);
        var customAccountType = accountTypeFaker.Generate();
        customAccountType.Value = "Checking"; // conflicts with a built-in type (case-insensitive check)
        helper.UserDataContext.AccountTypes.Add(customAccountType);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAccountTypes = false };

        // Act
        var act = async () =>
            await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("EnableBuiltInAccountTypesConflictError");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_EnableBuiltInAccountTypes_WhenNoConflict_Succeeds()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAccountTypes = true,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var accountTypeFaker = new AccountTypeFaker(helper.demoUser.Id);
        var customAccountType = accountTypeFaker.Generate();
        customAccountType.Value = "MyUniqueCustomType"; // no conflict with built-in types
        helper.UserDataContext.AccountTypes.Add(customAccountType);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAccountTypes = false };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.DisableBuiltInAccountTypes.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAccountTypes_WhenAlreadyDisabledAndSameValueRequested_DoesNotThrow()
    {
        // Arrange — built-ins already disabled; user has a conflicting custom type name, but
        // since the requested value equals the current value, validation is skipped entirely.
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAccountTypes = true,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var accountTypeFaker = new AccountTypeFaker(helper.demoUser.Id);
        var conflictingType = accountTypeFaker.Generate();
        conflictingType.Value = "Checking"; // would normally block re-enabling built-ins
        helper.UserDataContext.AccountTypes.Add(conflictingType);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAccountTypes = true };

        // Act — same value as current (true → true), should be a no-op
        var act = async () =>
            await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should().NotThrowAsync();
        helper.demoUser.UserSettings.DisableBuiltInAccountTypes.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAccountTypes_WhenAlreadyEnabledAndSameValueRequested_DoesNotThrow()
    {
        // Arrange — built-ins enabled (default); user has an account using a built-in type, but
        // since the requested value equals the current value, validation is skipped entirely.
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAccountTypes = false,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Type = "checking"; // would normally block disabling built-ins
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAccountTypes = false };

        // Act — same value as current (false → false), should be a no-op
        var act = async () =>
            await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should().NotThrowAsync();
        helper.demoUser.UserSettings.DisableBuiltInAccountTypes.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAssetTypes_WhenNoChange_ShouldNotUpdate()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAssetTypes = false,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAssetTypes = false };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.DisableBuiltInAssetTypes.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAssetTypes_WhenNoConflicts_Succeeds()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings { UserID = helper.demoUser.Id };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAssetTypes = true };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.DisableBuiltInAssetTypes.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAssetTypes_WhenAssetUsesBuiltInType_ClearsAssetType()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAssetTypes = false,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var assetFaker = new AssetFaker(helper.demoUser.Id);
        var asset = assetFaker.Generate();
        asset.Type = AssetTypeConstants
            .DefaultAssetTypes.Shuffle()
            .First()
            .Value.ToUpperInvariant();
        asset.Deleted = DateTime.UtcNow;

        helper.UserDataContext.Assets.Add(asset);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAssetTypes = true };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        asset.Type.Should().BeEmpty();
        helper.demoUser.UserSettings.DisableBuiltInAssetTypes.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_DisableBuiltInAssetTypes_WhenCustomTypeHasBuiltInParent_ClearsParent()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAssetTypes = false,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var assetTypeFaker = new AssetTypeFaker(helper.demoUser.Id);
        var customAssetType = assetTypeFaker.Generate();
        customAssetType.Parent = AssetTypeConstants
            .DefaultAssetTypes.Shuffle()
            .First(at => at.Parent == string.Empty)
            .Value;
        helper.UserDataContext.AssetTypes.Add(customAssetType);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAssetTypes = true };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        customAssetType.Parent.Should().BeEmpty();
        helper.demoUser.UserSettings.DisableBuiltInAssetTypes.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_EnableBuiltInAssetTypes_WhenConflictingCustomType_ThrowsEnableBuiltInAssetTypesConflictError()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAssetTypes = true,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);

        var assetTypeFaker = new AssetTypeFaker(helper.demoUser.Id);
        var customAssetType = assetTypeFaker.Generate();
        customAssetType.Value = AssetTypeConstants.DefaultAssetTypes.Shuffle().First().Value; // conflicts with a built-in type (case-insensitive check)
        helper.UserDataContext.AssetTypes.Add(customAssetType);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAssetTypes = false };

        // Act
        var act = async () =>
            await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("EnableBuiltInAssetTypesConflictError");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_EnableBuiltInAssetTypes_WhenNoConflicts_Succeeds()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            DisableBuiltInAssetTypes = true,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { DisableBuiltInAssetTypes = false };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.DisableBuiltInAssetTypes.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_EnableAutoCategorizer_WhenNotSpecified_ShouldNotUpdate()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            EnableAutoCategorizer = true,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { EnableAutoCategorizer = null };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.EnableAutoCategorizer.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_EnableAutoCategorizer_WhenSameValue_ShouldNotUpdate()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            EnableAutoCategorizer = true,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { EnableAutoCategorizer = true };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.EnableAutoCategorizer.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_EnableAutoCategorizer_WhenDifferentValue_ShouldUpdate()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            EnableAutoCategorizer = true,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { EnableAutoCategorizer = false };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.EnableAutoCategorizer.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_EnableAutoCategorizer_WhenNotTrained_ShouldThrowAutoCategorizerNotTrained()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            EnableAutoCategorizer = false,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest { EnableAutoCategorizer = true };

        // Act
        var act = async () =>
            await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutoCategorizerNotTrained");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_ChangeAutoCategorizerMinimumProbabilityPercentage_WhenSameValue_ShouldNotUpdate()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            AutoCategorizerMinimumProbabilityPercentage = 50,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest
        {
            AutoCategorizerMinimumProbabilityPercentage = 50,
        };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.AutoCategorizerMinimumProbabilityPercentage.Should().Be(50);
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_ChangeAutoCategorizerMinimumProbabilityPercentage_WhenDifferentValue_ShouldUpdate()
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            AutoCategorizerMinimumProbabilityPercentage = 50,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest
        {
            AutoCategorizerMinimumProbabilityPercentage = 75,
        };

        // Act
        await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        helper.demoUser.UserSettings.AutoCategorizerMinimumProbabilityPercentage.Should().Be(75);
    }

    [Theory]
    [InlineData(-10)]
    [InlineData(150)]
    public async Task UpdateUserSettingsAsync_ChangeAutoCategorizerMinimumProbabilityPercentage_WhenInvalidValue_ShouldThrowInvalidAutoCategorizerMinimumProbabilityPercentageError(
        int invalidValue
    )
    {
        // Arrange
        var helper = new TestHelper();

        var userSettingsService = CreateUserSettingsService(helper);

        helper.demoUser.UserSettings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            AutoCategorizerMinimumProbabilityPercentage = 50,
        };
        helper.UserDataContext.UserSettings.Add(helper.demoUser.UserSettings);
        helper.UserDataContext.SaveChanges();

        var request = new UserSettingsUpdateRequest
        {
            AutoCategorizerMinimumProbabilityPercentage = invalidValue,
        };

        // Act
        var act = async () =>
            await userSettingsService.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidAutoCategorizerMinimumProbabilityPercentageError");
    }
    #endregion

    [Theory]
    [InlineData(0, null, "InvalidLargeTransactionThresholdError")]
    [InlineData(null, 0, "InvalidRecurringReminderLeadTimeDaysError")]
    [InlineData(null, 366, "InvalidRecurringReminderLeadTimeDaysError")]
    public async Task UpdateUserSettingsAsync_WhenNotificationSettingIsOutOfRange_Rejects(
        int? threshold,
        int? leadTimeDays,
        string error
    )
    {
        var helper = new TestHelper();
        var service = CreateUserSettingsService(helper);
        helper.UserDataContext.UserSettings.Add(
            new UserSettings { UserID = helper.demoUser.Id }
        );
        await helper.UserDataContext.SaveChangesAsync();
        var request = new UserSettingsUpdateRequest
        {
            RecurringReminderLeadTimeDays = leadTimeDays,
        };
        if (threshold.HasValue)
        {
            request.LargeTransactionThreshold = (decimal)threshold.Value;
        }

        var update = () => service.UpdateUserSettingsAsync(helper.demoUser.Id, request);

        await update.Should().ThrowAsync<BudgetBoardServiceException>().WithMessage(error);
    }
}
