using System.Text.Json;
using BudgetBoard.Database.Models;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class RecurringRuleServiceTests
{
    private static readonly IStringLocalizer<ResponseStrings> ResponseLocalizer =
        TestHelper.CreateMockLocalizer<ResponseStrings>();

    #region GetOccurrences
    [Fact]
    public void GetOccurrences_ShouldHonorCadenceAnchorsAndMonthBoundaries()
    {
        var weeklyRule = CreateRule(RecurringCadenceUnitValues.Week, 1, new DateOnly(2026, 8, 3));
        var biweeklyRule = CreateRule(RecurringCadenceUnitValues.Week, 2, new DateOnly(2026, 8, 3));
        var monthlyRule = CreateRule(
            RecurringCadenceUnitValues.Month,
            1,
            new DateOnly(2026, 1, 31)
        );
        var yearlyRule = CreateRule(RecurringCadenceUnitValues.Year, 1, new DateOnly(2024, 2, 29));

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                weeklyRule,
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(
                new DateOnly(2026, 8, 3),
                new DateOnly(2026, 8, 10),
                new DateOnly(2026, 8, 17),
                new DateOnly(2026, 8, 24),
                new DateOnly(2026, 8, 31)
            );
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                biweeklyRule,
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(new DateOnly(2026, 8, 3), new DateOnly(2026, 8, 17), new DateOnly(2026, 8, 31));
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                monthlyRule,
                new DateOnly(2026, 2, 1),
                new DateOnly(2026, 3, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31));
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                yearlyRule,
                new DateOnly(2027, 1, 1),
                new DateOnly(2028, 12, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(new DateOnly(2027, 2, 28), new DateOnly(2028, 2, 29));
    }

    [Fact]
    public void GetOccurrences_ShouldSupportArbitraryIntervals()
    {
        var dailyRule = CreateRule(RecurringCadenceUnitValues.Day, 3, new DateOnly(2026, 8, 1));
        var weeklyRule = CreateRule(RecurringCadenceUnitValues.Week, 2, new DateOnly(2026, 8, 3));
        var monthlyRule = CreateRule(
            RecurringCadenceUnitValues.Month,
            2,
            new DateOnly(2026, 1, 31)
        );
        var yearlyRule = CreateRule(RecurringCadenceUnitValues.Year, 2, new DateOnly(2024, 2, 29));

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                dailyRule,
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 10),
                ResponseLocalizer
            )
            .Should()
            .Equal(
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 4),
                new DateOnly(2026, 8, 7),
                new DateOnly(2026, 8, 10)
            );
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                weeklyRule,
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(new DateOnly(2026, 8, 3), new DateOnly(2026, 8, 17), new DateOnly(2026, 8, 31));
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                monthlyRule,
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 7, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(
                new DateOnly(2026, 1, 31),
                new DateOnly(2026, 3, 31),
                new DateOnly(2026, 5, 31),
                new DateOnly(2026, 7, 31)
            );
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                yearlyRule,
                new DateOnly(2024, 1, 1),
                new DateOnly(2030, 12, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(
                new DateOnly(2024, 2, 29),
                new DateOnly(2026, 2, 28),
                new DateOnly(2028, 2, 29),
                new DateOnly(2030, 2, 28)
            );
    }

    [Fact]
    public void GetOccurrences_ShouldSupportMultipleOccurrencesPerUnit()
    {
        var dailyRule = CreateRule(
            RecurringCadenceUnitValues.Day,
            1,
            new DateOnly(2026, 8, 1),
            RecurringCadenceModeValues.PerUnit
        );
        var twiceWeeklyRule = CreateRule(
            RecurringCadenceUnitValues.Week,
            2,
            new DateOnly(2026, 8, 3),
            RecurringCadenceModeValues.PerUnit
        );
        var twiceMonthlyRule = CreateRule(
            RecurringCadenceUnitValues.Month,
            2,
            new DateOnly(2026, 1, 31),
            RecurringCadenceModeValues.PerUnit
        );
        var thriceYearlyRule = CreateRule(
            RecurringCadenceUnitValues.Year,
            3,
            new DateOnly(2024, 2, 29),
            RecurringCadenceModeValues.PerUnit
        );

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                dailyRule,
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 2),
                ResponseLocalizer
            )
            .Should()
            .Equal(new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 2));
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                twiceWeeklyRule,
                new DateOnly(2026, 8, 3),
                new DateOnly(2026, 8, 17),
                ResponseLocalizer
            )
            .Should()
            .Equal(
                new DateOnly(2026, 8, 3),
                new DateOnly(2026, 8, 6),
                new DateOnly(2026, 8, 10),
                new DateOnly(2026, 8, 13),
                new DateOnly(2026, 8, 17)
            );
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                twiceMonthlyRule,
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 3, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(
                new DateOnly(2026, 1, 31),
                new DateOnly(2026, 2, 14),
                new DateOnly(2026, 2, 28),
                new DateOnly(2026, 3, 15),
                new DateOnly(2026, 3, 31)
            );
        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                thriceYearlyRule,
                new DateOnly(2024, 1, 1),
                new DateOnly(2025, 12, 31),
                ResponseLocalizer
            )
            .Should()
            .Equal(
                new DateOnly(2024, 2, 29),
                new DateOnly(2024, 6, 30),
                new DateOnly(2024, 10, 30),
                new DateOnly(2025, 2, 28),
                new DateOnly(2025, 6, 29),
                new DateOnly(2025, 10, 29)
            );
    }

    [Fact]
    public void GetOccurrences_ShouldDeduplicateShortPerUnitPeriods()
    {
        var rule = CreateRule(
            RecurringCadenceUnitValues.Month,
            31,
            new DateOnly(2026, 2, 1),
            RecurringCadenceModeValues.PerUnit
        );

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                new DateOnly(2026, 2, 1),
                new DateOnly(2026, 2, 28),
                ResponseLocalizer
            )
            .Should()
            .Equal(Enumerable.Range(1, 28).Select(day => new DateOnly(2026, 2, day)).ToArray());
    }

    [Fact]
    public void GetOccurrences_ShouldReturnEmptyWhenRangeIsReversed()
    {
        var rule = CreateRule(RecurringCadenceUnitValues.Day, 1, new DateOnly(2026, 8, 1));

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                new DateOnly(2026, 8, 10),
                new DateOnly(2026, 8, 1),
                ResponseLocalizer
            )
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void GetOccurrences_ShouldReturnEmptyForInactiveRules()
    {
        var rule = CreateRule(RecurringCadenceUnitValues.Day, 1, new DateOnly(2026, 8, 1));
        rule.IsActive = false;

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 10),
                ResponseLocalizer
            )
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void GetOccurrences_ShouldReturnEmptyWhenRuleEndedBeforeRange()
    {
        var rule = CreateRule(RecurringCadenceUnitValues.Day, 1, new DateOnly(2026, 7, 1));
        rule.EndDate = new DateOnly(2026, 7, 31);

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 10),
                ResponseLocalizer
            )
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void GetOccurrences_ShouldReturnEmptyWhenRuleStartsAfterRange()
    {
        var rule = CreateRule(RecurringCadenceUnitValues.Day, 1, new DateOnly(2026, 9, 1));

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 31),
                ResponseLocalizer
            )
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void GetOccurrences_ShouldRejectUnsupportedUnitInDispatch()
    {
        var act = () =>
            RecurringRuleOccurrenceCalculator.GetOccurrences(
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 1),
                new DateOnly(2026, 8, 31),
                new RecurringCadence
                {
                    Version = 1,
                    Unit = "Fortnight",
                    Interval = 1,
                },
                ResponseLocalizer
            );

        act.Should()
            .Throw<RecurringCadenceValidationException>()
            .WithMessage("RecurringCadenceUnsupportedUnitError");
    }

    [Fact]
    public void GetOccurrences_ShouldFilterWeeklyPerUnitOccurrencesToRange()
    {
        var rule = CreateRule(
            RecurringCadenceUnitValues.Week,
            2,
            new DateOnly(2026, 8, 3),
            RecurringCadenceModeValues.PerUnit
        );

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                new DateOnly(2026, 8, 4),
                new DateOnly(2026, 8, 6),
                ResponseLocalizer
            )
            .Should()
            .Equal(new DateOnly(2026, 8, 6));
    }

    [Fact]
    public void GetOccurrences_ShouldFilterYearlyPerUnitOccurrencesToRange()
    {
        var rule = CreateRule(
            RecurringCadenceUnitValues.Year,
            3,
            new DateOnly(2024, 2, 29),
            RecurringCadenceModeValues.PerUnit
        );

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                new DateOnly(2024, 3, 1),
                new DateOnly(2024, 9, 1),
                ResponseLocalizer
            )
            .Should()
            .Equal(new DateOnly(2024, 6, 30));
    }

    [Fact]
    public void GetOccurrences_ShouldFilterYearlyOccurrencesToRange()
    {
        var rule = CreateRule(RecurringCadenceUnitValues.Year, 1, new DateOnly(2024, 2, 29));

        RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                new DateOnly(2027, 3, 1),
                new DateOnly(2028, 2, 29),
                ResponseLocalizer
            )
            .Should()
            .Equal(new DateOnly(2028, 2, 29));
    }

    #endregion
    #region RecurringCadenceSerializer
    [Fact]
    public void RecurringCadenceSerializer_ShouldValidateAndRoundTripV1Definition()
    {
        var cadence = new RecurringCadence
        {
            Version = 1,
            Unit = RecurringCadenceUnitValues.Month,
            Interval = 2,
        };

        var serialized = RecurringCadenceSerializer.Serialize(cadence, ResponseLocalizer);
        var deserialized = RecurringCadenceSerializer.Deserialize(serialized, ResponseLocalizer);

        deserialized.Version.Should().Be(1);
        deserialized.Unit.Should().Be(RecurringCadenceUnitValues.Month);
        deserialized.Interval.Should().Be(2);

        var apiJson = JsonSerializer.Serialize(
            new RecurringRuleCreateRequest { Cadence = cadence },
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        apiJson.Should().Contain("\"cadence\":{\"version\":1,\"unit\":\"Month\",\"interval\":2}");
        JsonSerializer
            .Deserialize<RecurringRuleCreateRequest>(
                apiJson,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
            )!
            .Cadence.Unit.Should()
            .Be(RecurringCadenceUnitValues.Month);
    }

    [Fact]
    public void RecurringCadenceSerializer_ShouldCanonicalizeUnitAndModeValues()
    {
        var perUnitCadence = new RecurringCadence
        {
            Version = 1,
            Unit = "mOnTh",
            Interval = 2,
            Mode = "perunit",
        };

        RecurringCadenceSerializer
            .Serialize(perUnitCadence, ResponseLocalizer)
            .Should()
            .Be("{\"version\":1,\"unit\":\"Month\",\"interval\":2,\"mode\":\"PerUnit\"}");

        var intervalCadence = RecurringCadenceSerializer.Deserialize(
            "{\"version\":1,\"unit\":\"WEEK\",\"interval\":2,\"mode\":\"INTERVAL\"}",
            ResponseLocalizer
        );
        intervalCadence.Unit.Should().Be(RecurringCadenceUnitValues.Week);
        intervalCadence.Interval.Should().Be(2);
        intervalCadence.Mode.Should().BeNull();
    }

    [Fact]
    public void RecurringCadenceSerializer_ShouldRejectUnsupportedDefinitions()
    {
        Action[] invalidDefinitions =
        [
            () =>
                RecurringCadenceSerializer.Validate(
                    new()
                    {
                        Version = 2,
                        Unit = RecurringCadenceUnitValues.Day,
                        Interval = 1,
                    },
                    ResponseLocalizer
                ),
            () =>
                RecurringCadenceSerializer.Validate(
                    new()
                    {
                        Version = 1,
                        Unit = "Fortnight",
                        Interval = 1,
                    },
                    ResponseLocalizer
                ),
            () =>
                RecurringCadenceSerializer.Validate(
                    new()
                    {
                        Version = 1,
                        Unit = RecurringCadenceUnitValues.Day,
                        Interval = 0,
                    },
                    ResponseLocalizer
                ),
            () =>
                RecurringCadenceSerializer.Validate(
                    new()
                    {
                        Version = 1,
                        Unit = RecurringCadenceUnitValues.Week,
                        Interval = 8,
                        Mode = RecurringCadenceModeValues.PerUnit,
                    },
                    ResponseLocalizer
                ),
            () =>
                RecurringCadenceSerializer.Validate(
                    new()
                    {
                        Version = 1,
                        Unit = RecurringCadenceUnitValues.Day,
                        Interval = 2,
                        Mode = RecurringCadenceModeValues.PerUnit,
                    },
                    ResponseLocalizer
                ),
            () =>
                RecurringCadenceSerializer.Validate(
                    new()
                    {
                        Version = 1,
                        Unit = RecurringCadenceUnitValues.Week,
                        Interval = 2,
                        Mode = "Unsupported",
                    },
                    ResponseLocalizer
                ),
            () =>
                RecurringCadenceSerializer.Deserialize(
                    "{\"version\":1,\"unit\":\"Day\"}",
                    ResponseLocalizer
                ),
            () => RecurringCadenceSerializer.Deserialize("not-json", ResponseLocalizer),
        ];

        foreach (var invalidDefinition in invalidDefinitions)
        {
            invalidDefinition.Should().Throw<RecurringCadenceValidationException>();
        }
    }

    #endregion
    #region ReadForecastAsync
    [Fact]
    public async Task ReadForecastAsync_ShouldSuppressOnlyTheNearestOccurrence()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.Cadence = RecurringCadenceSerializer.Serialize(
            new RecurringCadence
            {
                Version = 1,
                Unit = RecurringCadenceUnitValues.Day,
                Interval = 5,
            },
            ResponseLocalizer
        );
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 8, 4), 100);
        transaction.RecurringRule = rule;
        rule.Transactions.Add(transaction);
        await helper.UserDataContext.SaveChangesAsync();

        var forecast = await CreateService(helper, new DateOnly(2026, 8, 1))
            .ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 8, 1));

        forecast.Should().ContainSingle(item => item.Date == new DateOnly(2026, 8, 1));
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldLeaveEquallyCloseOccurrencesUnpaired()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.Cadence = RecurringCadenceSerializer.Serialize(
            new RecurringCadence
            {
                Version = 1,
                Unit = RecurringCadenceUnitValues.Day,
                Interval = 5,
            },
            ResponseLocalizer
        );
        var firstTransaction = AddTransaction(helper, account, new DateOnly(2026, 8, 4), 100);
        var secondTransaction = AddTransaction(helper, account, new DateOnly(2026, 8, 8), 100);
        firstTransaction.RecurringRule = rule;
        secondTransaction.RecurringRule = rule;
        rule.Transactions.Add(firstTransaction);
        rule.Transactions.Add(secondTransaction);
        await helper.UserDataContext.SaveChangesAsync();

        var forecast = await CreateService(helper, new DateOnly(2026, 8, 1))
            .ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 8, 1));

        forecast.Should().Contain(item => item.Date == new DateOnly(2026, 8, 1));
        forecast.Should().Contain(item => item.Date == new DateOnly(2026, 8, 6));
        forecast.Should().Contain(item => item.Date == new DateOnly(2026, 8, 11));
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldUseAutomaticMedianAndSkipMatchedOccurrences()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = new RecurringRule
        {
            UserID = helper.demoUser.Id,
            AccountID = account.ID,
            Account = account,
            MerchantName = "Rent",
            Category = "Housing",
            Subcategory = "Rent",
            Cadence = RecurringCadenceSerializer.Serialize(
                new()
                {
                    Version = 1,
                    Unit = RecurringCadenceUnitValues.Month,
                    Interval = 1,
                },
                ResponseLocalizer
            ),
            StartDate = new DateOnly(2026, 1, 1),
            IsActive = true,
            AmountMode = RecurringAmountMode.Automatic,
            Amount = 100,
        };
        var historicalTransactions = new[] { 100m, 120m, 140m }.Select(
            (amount, index) =>
                new Transaction
                {
                    Amount = amount,
                    Date = new DateOnly(2026, index + 1, 1),
                    MerchantName = "Rent",
                    Category = "Housing",
                    Subcategory = "Rent",
                    Source = TransactionSource.Manual,
                    AccountID = account.ID,
                    Account = account,
                    RecurringRule = rule,
                }
        );
        rule.Transactions = historicalTransactions.ToList();
        helper.UserDataContext.RecurringRules.Add(rule);
        await helper.UserDataContext.SaveChangesAsync();

        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        var forecast = await service.ReadForecastAsync(
            helper.demoUser.Id,
            new DateOnly(2026, 8, 1)
        );

        forecast.Should().ContainSingle();
        forecast[0].Date.Should().Be(new DateOnly(2026, 8, 1));
        forecast[0].Amount.Should().Be(120);

        var matchedTransaction = new Transaction
        {
            Amount = 120,
            Date = new DateOnly(2026, 8, 1),
            MerchantName = "Rent",
            Category = "Housing",
            Subcategory = "Rent",
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
            RecurringRule = rule,
        };
        helper.UserDataContext.Transactions.Add(matchedTransaction);
        await helper.UserDataContext.SaveChangesAsync();

        var suppressedForecast = await service.ReadForecastAsync(
            helper.demoUser.Id,
            new DateOnly(2026, 8, 1)
        );

        suppressedForecast.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldSuppressEachMatchedPerUnitOccurrence()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.Cadence = RecurringCadenceSerializer.Serialize(
            new RecurringCadence
            {
                Version = 1,
                Unit = RecurringCadenceUnitValues.Month,
                Interval = 2,
                Mode = RecurringCadenceModeValues.PerUnit,
            },
            ResponseLocalizer
        );
        rule.StartDate = new DateOnly(2026, 8, 1);
        var firstTransaction = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        var secondTransaction = AddTransaction(helper, account, new DateOnly(2026, 8, 16), 100);
        firstTransaction.RecurringRule = rule;
        secondTransaction.RecurringRule = rule;
        rule.Transactions.Add(firstTransaction);
        rule.Transactions.Add(secondTransaction);
        await helper.UserDataContext.SaveChangesAsync();

        var forecast = await CreateService(helper, new DateOnly(2026, 8, 1))
            .ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 8, 1));

        forecast.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldUseEmptyAccountNameWhenAccountNameIsNull()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        account.Name = null!;
        AddRule(helper, account);
        await helper.UserDataContext.SaveChangesAsync();

        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        var forecast = await service.ReadForecastAsync(
            helper.demoUser.Id,
            new DateOnly(2026, 8, 1)
        );

        forecast.Should().ContainSingle();
        forecast[0].AccountName.Should().BeEmpty();
    }

    #endregion
    #region MatchTransactionAsync
    [Fact]
    public async Task MatchTransactionAsync_ShouldMatchNormalizedFieldsWithinAmountTolerance()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(
            helper,
            account,
            merchantName: "Acme Coffee",
            category: "Food",
            subcategory: "Coffee",
            amount: 100
        );
        var transaction = new Transaction
        {
            Amount = 119,
            Date = new DateOnly(2026, 8, 4),
            MerchantName = " ACME-coffee ",
            Category = " food ",
            Subcategory = "COFFEE",
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        helper.UserDataContext.Transactions.Add(transaction);
        await helper.UserDataContext.SaveChangesAsync();

        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().Be(rule.ID);
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldMatchASecondPerUnitOccurrence()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.Cadence = RecurringCadenceSerializer.Serialize(
            new RecurringCadence
            {
                Version = 1,
                Unit = RecurringCadenceUnitValues.Month,
                Interval = 2,
                Mode = RecurringCadenceModeValues.PerUnit,
            },
            ResponseLocalizer
        );
        rule.StartDate = new DateOnly(2026, 8, 1);
        var transaction = new Transaction
        {
            Amount = 100,
            Date = new DateOnly(2026, 8, 16),
            MerchantName = rule.MerchantName,
            Category = rule.Category,
            Subcategory = rule.Subcategory,
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        helper.UserDataContext.Transactions.Add(transaction);
        await helper.UserDataContext.SaveChangesAsync();

        await CreateService(helper, new DateOnly(2026, 8, 1))
            .MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().Be(rule.ID);
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldMatchZeroAmountExactly()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account, amount: 0);
        var transaction = new Transaction
        {
            Amount = 0,
            Date = new DateOnly(2026, 8, 1),
            MerchantName = "Merchant",
            Category = "Category",
            Subcategory = "Subcategory",
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().Be(rule.ID);
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldTreatNullAndEmptyFieldsAsEquivalent()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.MerchantName = null;
        rule.Category = null;
        rule.Subcategory = null;
        await helper.UserDataContext.SaveChangesAsync();

        var transaction = new Transaction
        {
            Amount = 100,
            Date = new DateOnly(2026, 8, 1),
            MerchantName = string.Empty,
            Category = string.Empty,
            Subcategory = string.Empty,
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().Be(rule.ID);
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldMatchAtDateWindowBoundary()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        AddRule(helper, account);
        var transaction = new Transaction
        {
            Amount = 100,
            Date = new DateOnly(2026, 8, 6),
            MerchantName = "Merchant",
            Category = "Category",
            Subcategory = "Subcategory",
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().NotBeNull();
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldRejectOccurrencesOutsideDateWindow()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        AddRule(helper, account);
        var transaction = new Transaction
        {
            Amount = 100,
            Date = new DateOnly(2026, 8, 9),
            MerchantName = "Merchant",
            Category = "Category",
            Subcategory = "Subcategory",
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().BeNull();
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldLeaveAmbiguousMatchesUnassigned()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        AddRule(helper, account, amount: 100);
        AddRule(helper, account, amount: 100);
        var transaction = new Transaction
        {
            Amount = 100,
            Date = new DateOnly(2026, 8, 3),
            MerchantName = "Merchant",
            Category = "Category",
            Subcategory = "Subcategory",
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        helper.UserDataContext.Transactions.Add(transaction);
        await helper.UserDataContext.SaveChangesAsync();

        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().BeNull();
    }

    #endregion
    #region MatchingHelpers
    [Fact]
    public void IsTransactionMatch_ShouldIgnoreTheTransactionBeingMatched()
    {
        var rule = CreateRule(RecurringCadenceUnitValues.Month, 1, new DateOnly(2026, 8, 1));
        rule.MerchantName = "Merchant";
        rule.Category = "Category";
        rule.Subcategory = "Subcategory";
        rule.Amount = 100;
        var transaction = new Transaction
        {
            Amount = 100,
            Date = new DateOnly(2026, 8, 1),
            MerchantName = "Merchant",
            Category = "Category",
            Subcategory = "Subcategory",
            Source = TransactionSource.Manual,
            AccountID = rule.AccountID,
        };
        rule.Transactions.Add(transaction);

        var method = typeof(RecurringRuleService).GetMethod(
            "IsTransactionMatch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
        );

        method.Should().NotBeNull();
        method!.Invoke(null, [rule, transaction, ResponseLocalizer]).Should().Be(true);
    }

    [Fact]
    public void GetPairedOccurrences_ShouldInferRangeFromTransactionsWhenRangeIsOmitted()
    {
        var transactionDate = new DateOnly(2026, 8, 10);
        var rule = CreateRule(RecurringCadenceUnitValues.Day, 1, transactionDate);
        var transaction = new Transaction
        {
            Amount = 100,
            Date = transactionDate,
            Source = TransactionSource.Manual,
            AccountID = rule.AccountID,
        };
        rule.Transactions.Add(transaction);

        var method = typeof(RecurringRuleService).GetMethod(
            "GetPairedOccurrences",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
        );

        method.Should().NotBeNull();
        var pairs =
            (IReadOnlyDictionary<Transaction, DateOnly>)
                method!.Invoke(null, [rule, ResponseLocalizer, null, null, null])!;

        pairs.Should().ContainKey(transaction);
        pairs[transaction].Should().Be(transactionDate);
    }

    #endregion
    #region RecurringRuleCrud
    [Fact]
    public async Task CreateRecurringRuleAsync_ShouldRejectAMissingStartDate()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var service = CreateService(helper, new DateOnly(2026, 8, 1));
        var request = CreateRequest(account.ID);
        request.StartDate = DateOnly.MinValue;

        await AssertServiceException(
            () => service.CreateRecurringRuleAsync(helper.demoUser.Id, request),
            "RecurringRuleAccountAndStartDateRequiredError"
        );
    }

    [Fact]
    public async Task ReadRecurringRulesAsync_ShouldOnlyReturnRulesOwnedByUser()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        AddRule(helper, account);
        var otherUser = new ApplicationUser { UserName = "other-user" };
        helper.UserDataContext.Users.Add(otherUser);
        helper.UserDataContext.SaveChanges();
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        var otherUserRules = await service.ReadRecurringRulesAsync(otherUser.Id);
        var userRules = await service.ReadRecurringRulesAsync(helper.demoUser.Id);

        otherUserRules.Should().BeEmpty();
        userRules.Should().ContainSingle();
    }

    [Fact]
    public async Task ReadRecurringRulesAsync_ShouldReturnNullNextOccurrenceWhenRuleHasEnded()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.EndDate = new DateOnly(2026, 7, 31);
        await helper.UserDataContext.SaveChangesAsync();

        var response = await CreateService(helper, new DateOnly(2026, 8, 1))
            .ReadRecurringRulesAsync(helper.demoUser.Id);

        response.Should().ContainSingle();
        response[0].NextOccurrenceDate.Should().BeNull();
    }

    [Fact]
    public async Task CreateRecurringRuleAsync_ShouldCreateRuleWithAndWithoutTransactions()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await service.CreateRecurringRuleAsync(
            helper.demoUser.Id,
            CreateRequest(account.ID, amount: 42, endDate: new DateOnly(2026, 12, 31))
        );
        var rulesAfterCreate = await service.ReadRecurringRulesAsync(helper.demoUser.Id);
        rulesAfterCreate
            .Should()
            .ContainSingle(rule =>
                rule.AccountID == account.ID
                && rule.Amount == 42
                && rule.EndDate == new DateOnly(2026, 12, 31)
            );

        var transaction = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 75);
        var secondTransaction = AddTransaction(helper, account, new DateOnly(2026, 8, 2), 75);
        await service.CreateRecurringRuleAsync(
            helper.demoUser.Id,
            CreateRequest(account.ID, merchantName: "Attached", amount: 75),
            [transaction.ID, secondTransaction.ID]
        );

        var ruleWithTransaction = (
            await service.ReadRecurringRulesAsync(helper.demoUser.Id)
        ).Single(rule => rule.MerchantName == "Attached");
        ruleWithTransaction.MerchantName.Should().Be("Attached");
        ruleWithTransaction.MatchedTransactionCount.Should().Be(2);
        transaction.RecurringRuleID.Should().Be(ruleWithTransaction.ID);
        secondTransaction.RecurringRuleID.Should().Be(ruleWithTransaction.ID);
    }

    [Fact]
    public async Task CreateRecurringRuleAsync_ShouldCanonicalizeCadenceValues()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var request = CreateRequest(account.ID);
        request.Cadence = new()
        {
            Version = 1,
            Unit = "mOnTh",
            Interval = 2,
            Mode = "perunit",
        };

        await CreateService(helper, new DateOnly(2026, 8, 1))
            .CreateRecurringRuleAsync(helper.demoUser.Id, request);

        var response = (
            await CreateService(helper, new DateOnly(2026, 8, 1))
                .ReadRecurringRulesAsync(helper.demoUser.Id)
        ).Single();
        response.Cadence.Unit.Should().Be(RecurringCadenceUnitValues.Month);
        response.Cadence.Interval.Should().Be(2);
        response.Cadence.Mode.Should().Be(RecurringCadenceModeValues.PerUnit);
    }

    [Fact]
    public async Task CreateRecurringRuleAsync_ShouldRejectInvalidReferencesAndRequests()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await AssertServiceException(
            () =>
                service.CreateRecurringRuleAsync(helper.demoUser.Id, CreateRequest(Guid.NewGuid())),
            "RecurringRuleAccountNotFoundError"
        );
        await AssertServiceException(
            () =>
                service.CreateRecurringRuleAsync(
                    helper.demoUser.Id,
                    CreateRequest(account.ID),
                    [Guid.NewGuid()]
                ),
            "TransactionNotFoundError"
        );

        var otherAccount = AddAccount(helper, "Savings");
        var transaction = AddTransaction(helper, otherAccount, new DateOnly(2026, 8, 1), 100);
        await AssertServiceException(
            () =>
                service.CreateRecurringRuleAsync(
                    helper.demoUser.Id,
                    CreateRequest(account.ID),
                    [transaction.ID]
                ),
            "RecurringRuleAccountMismatchError"
        );

        var assignedRule = AddRule(helper, account);
        transaction = AddTransaction(
            helper,
            account,
            new DateOnly(2026, 8, 1),
            100,
            assignedRule.ID
        );
        await AssertServiceException(
            () =>
                service.CreateRecurringRuleAsync(
                    helper.demoUser.Id,
                    CreateRequest(account.ID),
                    [transaction.ID]
                ),
            "TransactionAlreadyRecurringError"
        );

        var invalidCadence = CreateRequest(account.ID);
        invalidCadence.Cadence = new() { Unit = "Daily" };
        await AssertServiceException(
            () => service.CreateRecurringRuleAsync(helper.demoUser.Id, invalidCadence),
            "RecurringRuleInvalidCadenceError"
        );

        var invalidAmountMode = CreateRequest(account.ID);
        invalidAmountMode.AmountMode = "Variable";
        await AssertServiceException(
            () => service.CreateRecurringRuleAsync(helper.demoUser.Id, invalidAmountMode),
            "RecurringRuleInvalidAmountModeError"
        );

        var missingAccount = CreateRequest(Guid.Empty);
        await AssertServiceException(
            () => service.CreateRecurringRuleAsync(helper.demoUser.Id, missingAccount),
            "RecurringRuleAccountAndStartDateRequiredError"
        );

        var missingStartDate = CreateRequest(account.ID);
        missingStartDate.StartDate = DateOnly.MinValue;
        await AssertServiceException(
            () => service.CreateRecurringRuleAsync(helper.demoUser.Id, missingStartDate),
            "RecurringRuleAccountAndStartDateRequiredError"
        );

        var invalidEndDate = CreateRequest(account.ID);
        invalidEndDate.EndDate = invalidEndDate.StartDate.AddDays(-1);
        await AssertServiceException(
            () => service.CreateRecurringRuleAsync(helper.demoUser.Id, invalidEndDate),
            "RecurringRuleEndDateBeforeStartDateError"
        );

        var zeroAmount = CreateRequest(account.ID);
        zeroAmount.Amount = 0;
        await AssertServiceException(
            () => service.CreateRecurringRuleAsync(helper.demoUser.Id, zeroAmount),
            "RecurringRuleZeroAmountError"
        );
    }

    [Fact]
    public async Task UpdateRecurringRuleAsync_ShouldUpdateRuleAndRejectInvalidReferences()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var replacementAccount = AddAccount(helper, "Savings");
        var rule = AddRule(helper, account);
        var service = CreateService(helper, new DateOnly(2026, 8, 1));
        var matchedTransaction = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        await service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [matchedTransaction.ID]);

        var request = new RecurringRuleUpdateRequest
        {
            ID = rule.ID,
            AccountID = replacementAccount.ID,
            MerchantName = "Updated Merchant",
            Category = "Updated Category",
            Subcategory = "Updated Subcategory",
            Cadence = new()
            {
                Version = 1,
                Unit = RecurringCadenceUnitValues.Week,
                Interval = 1,
            },
            StartDate = new DateOnly(2026, 7, 1),
            EndDate = new DateOnly(2026, 12, 31),
            IsActive = false,
            AmountMode = RecurringAmountModeValues.Automatic,
            Amount = 250,
        };

        await service.UpdateRecurringRuleAsync(helper.demoUser.Id, request);
        var response = (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();

        response.AccountID.Should().Be(replacementAccount.ID);
        response.MerchantName.Should().Be("Updated Merchant");
        response.Cadence.Unit.Should().Be(RecurringCadenceUnitValues.Week);
        response.Cadence.Interval.Should().Be(1);
        response.IsActive.Should().BeFalse();
        response.AmountMode.Should().Be(RecurringAmountModeValues.Automatic);
        response.Amount.Should().Be(250);
        // Moving a rule, such as to a replacement card, keeps its history.
        matchedTransaction.RecurringRuleID.Should().Be(rule.ID);

        request.ID = Guid.NewGuid();
        await AssertServiceException(
            () => service.UpdateRecurringRuleAsync(helper.demoUser.Id, request),
            "RecurringRuleNotFoundError"
        );

        request.ID = rule.ID;
        request.AccountID = Guid.NewGuid();
        await AssertServiceException(
            () => service.UpdateRecurringRuleAsync(helper.demoUser.Id, request),
            "RecurringRuleAccountNotFoundError"
        );
    }

    [Fact]
    public async Task DeleteRecurringRuleAsync_ShouldDeleteRuleAndRejectMissingRule()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        var transaction = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        await service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [transaction.ID]);

        await service.DeleteRecurringRuleAsync(helper.demoUser.Id, rule.ID);

        transaction.Deleted.Should().BeNull();
        transaction.RecurringRuleID.Should().BeNull();
        transaction.RecurringLinkSource.Should().BeNull();
        (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Should().BeEmpty();
        await AssertServiceException(
            () => service.DeleteRecurringRuleAsync(helper.demoUser.Id, rule.ID),
            "RecurringRuleNotFoundError"
        );
    }

    #endregion
    #region AdditionalForecastScenarios
    [Fact]
    public async Task ReadForecastAsync_ShouldFilterRulesAndCalculateAutomaticAmounts()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var hiddenAccount = AddAccount(helper, "Hidden", hideTransactions: true);
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        var fixedRule = AddRule(helper, account, amount: 10);
        var evenRule = AddRule(helper, account, merchantName: "Even", amount: 999);
        evenRule.AmountMode = RecurringAmountMode.Automatic;
        evenRule.Transactions =
        [
            AddTransaction(helper, account, new DateOnly(2026, 6, 1), 40),
            AddTransaction(helper, account, new DateOnly(2026, 7, 1), 60),
        ];
        var oneTransactionRule = AddRule(helper, account, merchantName: "One", amount: 88);
        oneTransactionRule.AmountMode = RecurringAmountMode.Automatic;
        oneTransactionRule.Transactions.Add(
            AddTransaction(helper, account, new DateOnly(2026, 7, 1), 33)
        );
        var deletedTransactionsRule = AddRule(helper, account, merchantName: "Deleted", amount: 77);
        deletedTransactionsRule.AmountMode = RecurringAmountMode.Automatic;
        deletedTransactionsRule.Transactions =
        [
            AddTransaction(helper, account, new DateOnly(2026, 6, 1), 12, deleted: DateTime.UtcNow),
            AddTransaction(helper, account, new DateOnly(2026, 7, 1), 14, deleted: DateTime.UtcNow),
        ];
        var endingRule = AddRule(helper, account, merchantName: "Ending", amount: 25);
        endingRule.EndDate = new DateOnly(2026, 12, 31);

        AddRule(helper, account, category: "Transfer", amount: 20);
        AddRule(helper, account, category: TransactionCategoriesConstants.HideFromBudgetsCategory);
        AddRule(helper, hiddenAccount, merchantName: "Hidden account");
        var inactiveRule = AddRule(helper, account, merchantName: "Inactive");
        inactiveRule.IsActive = false;
        var futureRule = AddRule(helper, account, merchantName: "Future");
        futureRule.StartDate = new DateOnly(2026, 9, 1);
        var endedRule = AddRule(helper, account, merchantName: "Ended");
        endedRule.EndDate = new DateOnly(2026, 7, 31);
        await helper.UserDataContext.SaveChangesAsync();

        var forecast = await service.ReadForecastAsync(
            helper.demoUser.Id,
            new DateOnly(2026, 8, 1)
        );

        forecast.Should().HaveCount(5);
        forecast.Should().ContainSingle(item => item.RuleID == fixedRule.ID && item.Amount == 10);
        forecast.Should().ContainSingle(item => item.RuleID == evenRule.ID && item.Amount == 50);
        forecast.Should().ContainSingle(item => item.RuleID == endingRule.ID && item.Amount == 25);
        forecast
            .Should()
            .ContainSingle(item => item.RuleID == oneTransactionRule.ID && item.Amount == 88);
        forecast
            .Should()
            .ContainSingle(item => item.RuleID == deletedTransactionsRule.ID && item.Amount == 77);

        (await service.ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 7, 1)))
            .Should()
            .BeEmpty();
        (await service.ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 9, 1)))
            .Should()
            .NotBeEmpty();
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldKeepOccurrenceWhenNearestTransactionsAreAmbiguous()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.StartDate = new DateOnly(2026, 8, 10);
        rule.Transactions =
        [
            AddTransaction(helper, account, new DateOnly(2026, 8, 8), 100),
            AddTransaction(helper, account, new DateOnly(2026, 8, 12), 100),
        ];
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        var forecast = await service.ReadForecastAsync(
            helper.demoUser.Id,
            new DateOnly(2026, 8, 1)
        );

        forecast
            .Should()
            .ContainSingle(item =>
                item.RuleID == rule.ID && item.Date == new DateOnly(2026, 8, 10)
            );
    }

    #endregion
    #region AdditionalTransactionMatching
    [Fact]
    public async Task MatchTransactionAsync_ShouldSkipExcludedTransactionsAndUnmatchedRules()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var inactiveRule = AddRule(helper, account, merchantName: "Inactive");
        inactiveRule.IsActive = false;
        var otherAccount = AddAccount(helper, "Other");
        AddRule(helper, otherAccount, merchantName: "Other account");
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        var skippedTransactions = new[]
        {
            new Transaction
            {
                Amount = 100,
                Date = new DateOnly(2026, 8, 1),
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
                RecurringRuleID = Guid.NewGuid(),
            },
            new Transaction
            {
                Amount = 100,
                Date = new DateOnly(2026, 8, 1),
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
                Deleted = DateTime.UtcNow,
            },
            new Transaction
            {
                Amount = 100,
                Date = new DateOnly(2026, 8, 1),
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
                Category = "Transfer",
            },
            new Transaction
            {
                Amount = 100,
                Date = new DateOnly(2026, 8, 1),
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
                Category = TransactionCategoriesConstants.HideFromBudgetsCategory,
            },
            new Transaction
            {
                Amount = 100,
                Date = new DateOnly(2026, 8, 1),
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
                SourceTransactionLink = new TransactionLink
                {
                    SourceTransactionID = Guid.NewGuid(),
                    TargetTransactionID = Guid.NewGuid(),
                },
            },
            new Transaction
            {
                Amount = 100,
                Date = new DateOnly(2026, 8, 1),
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
                TargetTransactionLink = new TransactionLink
                {
                    SourceTransactionID = Guid.NewGuid(),
                    TargetTransactionID = Guid.NewGuid(),
                },
            },
        };

        foreach (var transaction in skippedTransactions)
        {
            var initialRuleID = transaction.RecurringRuleID;
            await service.MatchTransactionAsync(helper.demoUser.Id, transaction);
            transaction.RecurringRuleID.Should().Be(initialRuleID);
        }

        var unmatchedRule = AddRule(helper, account, merchantName: "Expected");
        var unmatchedTransaction = new Transaction
        {
            Amount = 100,
            Date = new DateOnly(2026, 8, 1),
            MerchantName = "Different",
            Category = unmatchedRule.Category,
            Subcategory = unmatchedRule.Subcategory,
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        await service.MatchTransactionAsync(helper.demoUser.Id, unmatchedTransaction);
        unmatchedTransaction.RecurringRuleID.Should().BeNull();
    }

    #endregion
    #region AssignAndUnassignTransactionsAsync
    [Fact]
    public async Task AssignAndUnassignTransactionsAsync_ShouldManageAssignmentsAndRejectInvalidReferences()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var otherAccount = AddAccount(helper, "Savings");
        var rule = AddRule(helper, account);
        var otherRule = AddRule(helper, account, merchantName: "Other");
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await AssertServiceException(
            () =>
                service.AssignTransactionsAsync(
                    helper.demoUser.Id,
                    Guid.NewGuid(),
                    [Guid.NewGuid()]
                ),
            "RecurringRuleNotFoundError"
        );

        var transaction = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        await service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [transaction.ID]);
        transaction.RecurringRuleID.Should().Be(rule.ID);

        await service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [transaction.ID]);
        transaction.RecurringRuleID.Should().Be(rule.ID);

        await AssertServiceException(
            () =>
                service.AssignTransactionsAsync(helper.demoUser.Id, otherRule.ID, [transaction.ID]),
            "TransactionAlreadyRecurringError"
        );

        var otherAccountTransaction = AddTransaction(
            helper,
            otherAccount,
            new DateOnly(2026, 8, 1),
            100
        );
        await AssertServiceException(
            () =>
                service.AssignTransactionsAsync(
                    helper.demoUser.Id,
                    rule.ID,
                    [otherAccountTransaction.ID]
                ),
            "RecurringRuleAccountMismatchError"
        );
        await AssertServiceException(
            () => service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [Guid.NewGuid()]),
            "TransactionNotFoundError"
        );

        await service.UnassignTransactionAsync(helper.demoUser.Id, transaction.ID);
        transaction.RecurringRuleID.Should().BeNull();
        await AssertServiceException(
            () => service.UnassignTransactionAsync(helper.demoUser.Id, Guid.NewGuid()),
            "TransactionNotFoundError"
        );
    }

    [Fact]
    public async Task AssignTransactionsAsync_ShouldAssignAllTransactionsAfterValidation()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var otherAccount = AddAccount(helper, "Savings");
        var rule = AddRule(helper, account);
        var firstTransaction = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        var secondTransaction = AddTransaction(helper, account, new DateOnly(2026, 8, 2), 100);
        var otherAccountTransaction = AddTransaction(
            helper,
            otherAccount,
            new DateOnly(2026, 8, 3),
            100
        );
        var service = CreateService(helper, new DateOnly(2026, 8, 1));

        await service.AssignTransactionsAsync(
            helper.demoUser.Id,
            rule.ID,
            [firstTransaction.ID, secondTransaction.ID]
        );

        firstTransaction.RecurringRuleID.Should().Be(rule.ID);
        secondTransaction.RecurringRuleID.Should().Be(rule.ID);

        await AssertServiceException(
            () =>
                service.AssignTransactionsAsync(
                    helper.demoUser.Id,
                    rule.ID,
                    [firstTransaction.ID, otherAccountTransaction.ID]
                ),
            "RecurringRuleAccountMismatchError"
        );
        otherAccountTransaction.RecurringRuleID.Should().BeNull();
    }

    #endregion
    #region FlexibleMatching
    public static TheoryData<string, string?, string?, bool> MerchantCases =>
        new()
        {
            { "reference number differs", "NETFLIX.COM 8842", "NETFLIX.COM 9921", true },
            { "bank adds a location", "Netflix", "NETFLIX.COM LOS GATOS CA", true },
            { "payment processor prefix", "Spotify", "PAYPAL *SPOTIFY P1234", true },
            { "possessive", "McDonald's", "MCDONALDS #4411", true },
            { "longer word is not the same merchant", "Apple", "APPLEBEES 221", false },
            { "different merchant", "Netflix", "Hulu", false },
            { "different numbered check", "Check 1001", "Check 1002", false },
            { "only some words shared", "Duke Energy Florida", "DUKE ENERGY OHIO", false },
            { "missing merchant", "Netflix", null, false },
        };

    [Theory]
    [MemberData(nameof(MerchantCases))]
    public async Task MatchTransactionAsync_ShouldCompareDistinctiveMerchantWords(
        string scenario,
        string? ruleMerchant,
        string? merchant,
        bool expected
    )
    {
        var (_, transaction) = await MatchAsync(
            rule => rule.MerchantName = ruleMerchant,
            transaction =>
            {
                transaction.MerchantName = merchant;
                transaction.Category = null;
                transaction.Subcategory = null;
            }
        );

        transaction.RecurringRuleID.HasValue.Should().Be(expected, scenario);
    }

    [Theory]
    [InlineData(RecurringAmountMode.Automatic, 125, true)]
    [InlineData(RecurringAmountMode.Automatic, 300, true)]
    [InlineData(RecurringAmountMode.Automatic, 30, true)]
    [InlineData(RecurringAmountMode.Automatic, 900, false)]
    [InlineData(RecurringAmountMode.Automatic, -100, false)]
    [InlineData(RecurringAmountMode.Fixed, 125, true)]
    [InlineData(RecurringAmountMode.Fixed, 300, false)]
    public async Task MatchTransactionAsync_ShouldAllowAmountsToVary(
        RecurringAmountMode amountMode,
        int amount,
        bool expected
    )
    {
        var (_, transaction) = await MatchAsync(
            rule => rule.AmountMode = amountMode,
            transaction => transaction.Amount = amount
        );

        transaction.RecurringRuleID.HasValue.Should().Be(expected);
        if (expected)
        {
            transaction.RecurringLinkSource.Should().Be(RecurringLinkSource.Flexible);
        }
    }

    [Theory]
    [InlineData(RecurringCadenceUnitValues.Month, 7, true)]
    [InlineData(RecurringCadenceUnitValues.Month, 8, false)]
    [InlineData(RecurringCadenceUnitValues.Year, 21, true)]
    [InlineData(RecurringCadenceUnitValues.Year, 22, false)]
    public async Task MatchTransactionAsync_ShouldScaleTheDateWindowWithTheCadence(
        string unit,
        int daysLate,
        bool expected
    )
    {
        var (_, transaction) = await MatchAsync(
            rule => rule.Cadence = SerializeCadence(unit),
            transaction => transaction.Date = new DateOnly(2026, 8, 1).AddDays(daysLate)
        );

        transaction.RecurringRuleID.HasValue.Should().Be(expected);
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldChooseTheRuleWithTheClosestAmount()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var closest = AddRule(helper, account, amount: -10);
        AddRule(helper, account, amount: -11);
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 9, 1), -10);

        await CreateService(helper, new DateOnly(2026, 9, 1))
            .MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().Be(closest.ID);
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldChooseTheMoreSpecificMerchant()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        AddRule(helper, account, merchantName: "Apple");
        var specific = AddRule(helper, account, merchantName: "Apple Music");
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 9, 1), 100);
        transaction.MerchantName = "APPLE MUSIC 7731";

        await CreateService(helper, new DateOnly(2026, 9, 1))
            .MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().Be(specific.ID);
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldNotMistakeEverydayPurchasesForAMembership()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account, merchantName: "Costco", amount: -65);
        rule.AmountMode = RecurringAmountMode.Automatic;
        rule.Cadence = SerializeCadence(RecurringCadenceUnitValues.Year);
        await helper.UserDataContext.SaveChangesAsync();
        var groceries = new[] { new DateOnly(2027, 6, 10), new DateOnly(2027, 7, 28) }
            .Select(date => AddCostco(date, -140))
            .ToList();
        var membership = AddCostco(new DateOnly(2027, 8, 3), -70);
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2027, 8, 3));

        await service.MatchTransactionAsync(helper.demoUser.Id, groceries[1]);
        await service.MatchTransactionAsync(helper.demoUser.Id, membership);

        groceries.Should().OnlyContain(transaction => transaction.RecurringRuleID == null);
        membership.RecurringRuleID.Should().Be(rule.ID);

        Transaction AddCostco(DateOnly date, decimal amount)
        {
            var transaction = AddTransaction(helper, account, date, amount);
            transaction.MerchantName = "COSTCO WHSE #0123";
            return transaction;
        }
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldReplaceAFlexibleMatchWithAStrictOne()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.AmountMode = RecurringAmountMode.Automatic;
        var first = AddTransaction(helper, account, new DateOnly(2026, 8, 30), 160);
        var service = CreateService(helper, new DateOnly(2026, 9, 1));
        await service.MatchTransactionAsync(helper.demoUser.Id, first);
        await helper.UserDataContext.SaveChangesAsync();
        first.RecurringRuleID.Should().Be(rule.ID);

        var second = AddTransaction(helper, account, new DateOnly(2026, 9, 4), 100);
        await service.MatchTransactionAsync(helper.demoUser.Id, second);

        second.RecurringRuleID.Should().Be(rule.ID);
        second.RecurringLinkSource.Should().Be(RecurringLinkSource.Strict);
        first.RecurringRuleID.Should().BeNull();
    }

    [Fact]
    public async Task MatchTransactionAsync_ShouldLearnNamesTheUserConfirms()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account, merchantName: "Water");
        var confirmed = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        confirmed.MerchantName = "CITY UTILITY SVC 111";
        var next = AddTransaction(helper, account, new DateOnly(2026, 9, 2), 100);
        next.MerchantName = "CITY UTILITY SVC 222";
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 9, 2));

        await service.MatchTransactionAsync(helper.demoUser.Id, next);
        next.RecurringRuleID.Should().BeNull();

        await service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [confirmed.ID]);
        await service.MatchTransactionAsync(helper.demoUser.Id, next);
        next.RecurringRuleID.Should().Be(rule.ID);
    }

    [Fact]
    public async Task MatchUpdatedTransactionAsync_ShouldNotFlexiblyMatchPastOrUnchangedTransactions()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        var past = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 125);
        var recent = AddTransaction(helper, account, new DateOnly(2027, 1, 1), 125);
        var service = CreateService(helper, new DateOnly(2027, 1, 2));

        await service.MatchUpdatedTransactionAsync(helper.demoUser.Id, past, true);
        await service.MatchUpdatedTransactionAsync(helper.demoUser.Id, recent, false);
        past.RecurringRuleID.Should().BeNull();
        recent.RecurringRuleID.Should().BeNull();

        await service.MatchUpdatedTransactionAsync(helper.demoUser.Id, recent, true);
        recent.RecurringRuleID.Should().Be(rule.ID);
    }

    [Fact]
    public async Task UnassignTransactionAsync_ShouldRememberTheChoiceUntilReassigned()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 9, 1), 100);
        var service = CreateService(helper, new DateOnly(2026, 9, 1));
        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);
        await helper.UserDataContext.SaveChangesAsync();
        transaction.RecurringRuleID.Should().Be(rule.ID);

        await service.UnassignTransactionAsync(helper.demoUser.Id, transaction.ID);
        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);
        transaction.RecurringRuleID.Should().BeNull();
        (await service.ReadMatchesAsync(helper.demoUser.Id, rule.ID)).Should().BeEmpty();

        await service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [transaction.ID]);
        transaction.RecurringRuleID.Should().Be(rule.ID);
        transaction.RecurringLinkSource.Should().Be(RecurringLinkSource.Manual);
        helper.UserDataContext.RecurringRuleExclusions.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadMatchesAsync_ShouldSeparateClearMatchesFromReviewItemsWithoutChangingThem()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account, merchantName: "Duke Energy Florida");
        var clear = AddNamed(new DateOnly(2026, 8, 2), 130, "DUKE ENERGY FLORIDA 88");
        var late = AddNamed(new DateOnly(2026, 9, 10), 100, "Duke Energy Florida");
        var similar = AddNamed(new DateOnly(2026, 10, 1), 100, "Duke Energy Ohio");
        AddNamed(new DateOnly(2026, 11, 1), 100, "Grocer");
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 11, 2));

        var matches = await service.ReadMatchesAsync(helper.demoUser.Id, rule.ID);

        matches
            .Select(match => (match.TransactionID, match.Reason, match.IsClearMatch))
            .Should()
            .Equal(
                (similar.ID, "SimilarMerchant", false),
                (late.ID, "DifferentDate", false),
                (clear.ID, "Clear", true)
            );
        helper
            .UserDataContext.Transactions.Should()
            .OnlyContain(transaction => transaction.RecurringRuleID == null);

        await service.ExcludeTransactionsAsync(helper.demoUser.Id, rule.ID, [similar.ID, late.ID]);
        (await service.ReadMatchesAsync(helper.demoUser.Id, rule.ID))
            .Should()
            .ContainSingle(match => match.TransactionID == clear.ID);

        await service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [clear.ID]);
        await AssertServiceException(
            () => service.ExcludeTransactionsAsync(helper.demoUser.Id, rule.ID, [clear.ID]),
            "TransactionAlreadyRecurringError"
        );

        var otherAccountTransaction = AddTransaction(
            helper,
            AddAccount(helper, "Savings"),
            new DateOnly(2026, 8, 1),
            100
        );
        await AssertServiceException(
            () =>
                service.ExcludeTransactionsAsync(
                    helper.demoUser.Id,
                    rule.ID,
                    [otherAccountTransaction.ID]
                ),
            "RecurringRuleAccountMismatchError"
        );
        rule.Exclusions.Should()
            .NotContain(exclusion => exclusion.TransactionID == otherAccountTransaction.ID);

        Transaction AddNamed(DateOnly date, decimal amount, string merchantName)
        {
            var transaction = AddTransaction(helper, account, date, amount);
            transaction.MerchantName = merchantName;
            return transaction;
        }
    }

    [Fact]
    public async Task ReadMatchesAsync_ShouldOnlySuggestTransactionsForRulesWithoutAMerchant()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.MerchantName = null;
        rule.Subcategory = null;
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 9, 1), 100);
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 9, 1));

        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);

        transaction.RecurringRuleID.Should().BeNull();
        (await service.ReadMatchesAsync(helper.demoUser.Id, rule.ID))
            .Should()
            .ContainSingle(match => match.Reason == "AnyMerchant" && !match.IsClearMatch);
    }

    [Fact]
    public async Task CreateRecurringRuleAsync_ShouldLinkClearPastMatches()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var selected = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        var varied = AddTransaction(helper, account, new DateOnly(2026, 9, 3), 130);
        var late = AddTransaction(helper, account, new DateOnly(2026, 10, 10), 100);
        var service = CreateService(helper, new DateOnly(2026, 10, 11));

        await service.CreateRecurringRuleAsync(
            helper.demoUser.Id,
            CreateRequest(account.ID),
            [selected.ID]
        );

        selected.RecurringLinkSource.Should().Be(RecurringLinkSource.Manual);
        varied.RecurringRuleID.Should().Be(selected.RecurringRuleID);
        late.RecurringRuleID.Should().BeNull();
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldCountALateFlexibleMatchAsPaid()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        AddRule(helper, account).StartDate = new DateOnly(2026, 9, 10);
        await helper.UserDataContext.SaveChangesAsync();
        // Paid seven days early, further out than the strict window.
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 9, 3), 100);
        var service = CreateService(helper, new DateOnly(2026, 9, 4));
        (await service.ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 9, 1)))
            .Should()
            .ContainSingle();

        await service.MatchTransactionAsync(helper.demoUser.Id, transaction);
        await helper.UserDataContext.SaveChangesAsync();

        transaction.RecurringRuleID.Should().NotBeNull();
        (await service.ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 9, 1)))
            .Should()
            .BeEmpty();
    }

    /// <summary>
    /// Guards existing rules: over many generated rules and transactions, every association the
    /// strict check alone would make must still be made, to the same rule.
    /// </summary>
    [Fact]
    public async Task MatchTransactionAsync_ShouldKeepEveryStrictMatch()
    {
        var strictCheck = typeof(RecurringRuleService).GetMethod(
            "IsTransactionMatch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
        )!;
        string?[] merchants = ["Power Co", "POWER CO 118", "Netflix", "NETFLIX.COM 42", "", null];
        string?[] categories = ["Bills", "bills ", "Fun", "", null];
        string[] units =
        [
            RecurringCadenceUnitValues.Day,
            RecurringCadenceUnitValues.Week,
            RecurringCadenceUnitValues.Month,
            RecurringCadenceUnitValues.Year,
        ];
        var strictCount = 0;
        var flexibleCount = 0;

        for (var seed = 0; seed < 80; seed++)
        {
            var random = new Random(seed);
            var helper = new TestHelper();
            var account = AddAccount(helper);
            var baseline = new List<RecurringRule>();
            for (var index = 0; index < 4; index++)
            {
                var rule = AddRule(helper, account, amount: random.Next(80, 125));
                rule.MerchantName = Pick(random, merchants);
                rule.Category = Pick(random, categories);
                rule.Subcategory = null;
                rule.Cadence = SerializeCadence(Pick(random, units)!, random.Next(1, 4));
                rule.AmountMode = Pick(
                    random,
                    [RecurringAmountMode.Fixed, RecurringAmountMode.Automatic]
                );
                rule.StartDate = new DateOnly(2026, 1, random.Next(1, 29));
                baseline.Add(
                    new RecurringRule
                    {
                        ID = rule.ID,
                        UserID = rule.UserID,
                        AccountID = rule.AccountID,
                        MerchantName = rule.MerchantName,
                        Category = rule.Category,
                        Cadence = rule.Cadence,
                        StartDate = rule.StartDate,
                        AmountMode = rule.AmountMode,
                        Amount = rule.Amount,
                    }
                );
            }
            await helper.UserDataContext.SaveChangesAsync();
            var service = CreateService(helper, new DateOnly(2027, 1, 1));

            for (var index = 0; index < 40; index++)
            {
                var transaction = AddTransaction(
                    helper,
                    account,
                    new DateOnly(2026, 1, 1).AddDays(random.Next(0, 365)),
                    random.Next(70, 160)
                );
                transaction.MerchantName = Pick(random, merchants);
                transaction.Category = Pick(random, categories);
                transaction.Subcategory = null;
                await helper.UserDataContext.SaveChangesAsync();
                var copy = new Transaction
                {
                    ID = transaction.ID,
                    AccountID = transaction.AccountID,
                    Amount = transaction.Amount,
                    Date = transaction.Date,
                    MerchantName = transaction.MerchantName,
                    Category = transaction.Category,
                    Source = transaction.Source,
                };
                var expected = baseline
                    .Where(rule => (bool)strictCheck.Invoke(null, [rule, copy, ResponseLocalizer])!)
                    .ToList();

                await service.MatchTransactionAsync(helper.demoUser.Id, transaction);
                await helper.UserDataContext.SaveChangesAsync();

                if (expected.Count == 1)
                {
                    expected[0].Transactions.Add(copy);
                    transaction
                        .RecurringRuleID.Should()
                        .Be(expected[0].ID, $"seed {seed}, transaction {index}");
                    transaction.RecurringLinkSource.Should().Be(RecurringLinkSource.Strict);
                }
            }

            foreach (var copy in baseline.SelectMany(rule => rule.Transactions))
            {
                helper
                    .UserDataContext.Transactions.Single(transaction => transaction.ID == copy.ID)
                    .RecurringLinkSource.Should()
                    .Be(
                        RecurringLinkSource.Strict,
                        $"seed {seed}: strict links are never released"
                    );
                strictCount++;
            }
            flexibleCount += helper.UserDataContext.Transactions.Count(transaction =>
                transaction.RecurringLinkSource == RecurringLinkSource.Flexible
            );
        }

        strictCount.Should().BeGreaterThan(100);
        flexibleCount.Should().BeGreaterThan(100);

        static T Pick<T>(Random random, T[] values) => values[random.Next(values.Length)];
    }

    private static async Task<(RecurringRule Rule, Transaction Transaction)> MatchAsync(
        Action<RecurringRule> configureRule,
        Action<Transaction> configureTransaction
    )
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        configureRule(rule);
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        configureTransaction(transaction);
        await helper.UserDataContext.SaveChangesAsync();

        await CreateService(helper, transaction.Date)
            .MatchTransactionAsync(helper.demoUser.Id, transaction);

        return (rule, transaction);
    }

    private static string SerializeCadence(string unit, int interval = 1) =>
        RecurringCadenceSerializer.Serialize(
            new()
            {
                Version = 1,
                Unit = unit,
                Interval = interval,
            },
            ResponseLocalizer
        );

    #endregion
    #region AmountEstimates

    private static readonly DateOnly EstimateDate = new(2026, 8, 1);

    [Theory]
    [InlineData(new double[] { }, 100, 50, 150, false)]
    [InlineData(new double[] { 80 }, 100, 50, 150, false)]
    [InlineData(new double[] { 80, 90 }, 85, 42.5, 127.5, false)]
    [InlineData(new double[] { 80, 90, 130 }, 90, 80, 130, true)]
    [InlineData(new double[] { 10, 20, 60, 70, 80, 90, 100, 110 }, 85, 60, 110, true)]
    public async Task Estimate_ShouldUseRecentPaymentsWhenAmountVaries(
        double[] amounts,
        double expected,
        double smallest,
        double largest,
        bool isRangeFromHistory
    )
    {
        var response = await ReadEstimateAsync(
            amounts.Select(
                (amount, index) => (EstimateDate.AddMonths(index - amounts.Length), (decimal)amount)
            )
        );

        response.EstimatedAmount.Should().Be((decimal)expected);
        response.SmallestAmount.Should().Be((decimal)smallest);
        response.LargestAmount.Should().Be((decimal)largest);
        response.IsRangeFromHistory.Should().Be(isRangeFromHistory);
        response.ChangedAmount.Should().BeNull();
        response.Amount.Should().Be(100, "the saved amount is never rewritten");
    }

    [Fact]
    public async Task Estimate_ShouldOrderExpenseRangeByMagnitudeAndIgnoreRefunds()
    {
        var response = await ReadEstimateAsync(
            [
                (new DateOnly(2026, 4, 1), -90),
                (new DateOnly(2026, 5, 1), -210),
                (new DateOnly(2026, 6, 1), -140),
                (new DateOnly(2026, 6, 20), 140),
            ]
        );

        response.EstimatedAmount.Should().Be(-140);
        response.SmallestAmount.Should().Be(-90);
        response.LargestAmount.Should().Be(-210);
    }

    [Theory]
    [InlineData(80)]
    [InlineData(95)]
    public async Task Estimate_ShouldIgnoreRefundsWhenThereAreAsManyAsPayments(double refund)
    {
        // The saved amount is 100, so money out is the refund.
        var pair = await ReadEstimateAsync(
            [(new DateOnly(2026, 6, 1), 80), (new DateOnly(2026, 6, 5), -(decimal)refund)],
            RecurringAmountMode.Fixed
        );
        var pairs = await ReadEstimateAsync(
            [
                (new DateOnly(2026, 5, 1), 70),
                (new DateOnly(2026, 5, 5), -(decimal)refund),
                (new DateOnly(2026, 6, 1), 80),
                (new DateOnly(2026, 6, 5), -(decimal)refund),
            ]
        );

        pair.ChangedAmount.Should().Be(80);
        pairs.EstimatedAmount.Should().Be(75);
    }

    [Fact]
    public async Task Estimate_ShouldFollowTheSeasonBetterThanTheMedian()
    {
        // Two years of a power bill that peaks in summer, 10% higher in the second year.
        decimal[] monthly = [130, 120, 100, 80, 90, 150, 200, 210, 160, 100, 90, 120];
        decimal GetBill(DateOnly date) => monthly[date.Month - 1] * (date.Year == 2024 ? 1 : 1.1m);
        var payments = Enumerable
            .Range(0, 24)
            .Select(index => new DateOnly(2024, 1, 1).AddMonths(index))
            .Select(date => (date, GetBill(date)))
            .ToList();
        var sorted = payments.Select(payment => payment.Item2).Order().ToList();
        var median = (sorted[11] + sorted[12]) / 2;

        decimal estimateError = 0;
        decimal medianError = 0;
        for (var month = 1; month <= 12; month++)
        {
            var today = new DateOnly(2026, month, 1);
            var actual = monthly[month - 1] * 1.21m;
            var response = await ReadEstimateAsync(payments, today: today);
            estimateError += Math.Abs(response.EstimatedAmount - actual);
            medianError += Math.Abs(median - actual);
        }

        estimateError.Should().BeLessThan(medianError / 2);
    }

    [Theory]
    [InlineData(1.2, 120)]
    [InlineData(5, 200)]
    [InlineData(0.1, 50)]
    public async Task Estimate_ShouldLimitTheChangeSinceLastYear(double change, double expected)
    {
        var payments = Enumerable
            .Range(1, 14)
            .Select(monthsAgo =>
                (EstimateDate.AddMonths(-monthsAgo), monthsAgo <= 3 ? 100 * (decimal)change : 100)
            );

        var response = await ReadEstimateAsync([.. payments, (EstimateDate.AddMonths(-15), 100)]);

        response.EstimatedAmount.Should().Be((decimal)expected);
    }

    [Fact]
    public async Task Estimate_ShouldNotFollowOneOddRecentBill()
    {
        var payments = Enumerable
            .Range(1, 15)
            .Select(monthsAgo =>
                (EstimateDate.AddMonths(-monthsAgo), monthsAgo == 1 ? 900m : 100m)
            );

        var response = await ReadEstimateAsync(payments);

        response.EstimatedAmount.Should().Be(100);
    }

    [Fact]
    public async Task Estimate_ShouldUseLastThreePaymentsForInfrequentRules()
    {
        var response = await ReadEstimateAsync(
            [
                (new DateOnly(2022, 8, 1), 50),
                (new DateOnly(2023, 8, 1), 100),
                (new DateOnly(2024, 8, 1), 110),
                (new DateOnly(2025, 8, 1), 125),
            ],
            unit: RecurringCadenceUnitValues.Year
        );

        response.EstimatedAmount.Should().Be(110);
        response.SmallestAmount.Should().Be(100);
        response.LargestAmount.Should().Be(125);
    }

    [Theory]
    [InlineData(100, null)]
    [InlineData(115, 115.0)]
    public async Task Estimate_ShouldKeepFixedAmountAndReportChange(double latest, double? changed)
    {
        var response = await ReadEstimateAsync(
            [(new DateOnly(2026, 6, 1), 90), (new DateOnly(2026, 7, 1), (decimal)latest)],
            RecurringAmountMode.Fixed
        );

        response.EstimatedAmount.Should().Be(100);
        response.SmallestAmount.Should().Be(100);
        response.LargestAmount.Should().Be(100);
        response.ChangedAmount.Should().Be((decimal?)changed);
    }

    [Fact]
    public async Task Estimate_ShouldBeTheSameInTheRuleListAndForecast()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.AmountMode = RecurringAmountMode.Automatic;
        rule.StartDate = new DateOnly(2026, 5, 1);
        AddTransaction(helper, account, new DateOnly(2026, 5, 1), 80, rule.ID);
        AddTransaction(helper, account, new DateOnly(2026, 6, 1), 130, rule.ID);
        AddTransaction(helper, account, new DateOnly(2026, 7, 1), 90, rule.ID);
        var service = CreateService(helper, EstimateDate);

        var response = (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();
        var occurrence = (
            await service.ReadForecastAsync(helper.demoUser.Id, EstimateDate)
        ).Single();

        occurrence.Date.Should().Be(response.NextOccurrenceDate);
        occurrence.Amount.Should().Be(90).And.Be(response.EstimatedAmount);
        occurrence.SmallestAmount.Should().Be(80).And.Be(response.SmallestAmount);
        occurrence.LargestAmount.Should().Be(130).And.Be(response.LargestAmount);
        occurrence.IsRangeFromHistory.Should().BeTrue();
    }

    private static async Task<IRecurringRuleResponse> ReadEstimateAsync(
        IEnumerable<(DateOnly Date, decimal Amount)> payments,
        RecurringAmountMode amountMode = RecurringAmountMode.Automatic,
        string unit = RecurringCadenceUnitValues.Month,
        DateOnly? today = null
    )
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.StartDate = new DateOnly(2022, 8, 1);
        rule.AmountMode = amountMode;
        rule.Cadence = SerializeCadence(unit);
        foreach (var (date, amount) in payments)
        {
            AddTransaction(helper, account, date, amount, rule.ID);
        }

        var service = CreateService(helper, today ?? EstimateDate);
        return (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();
    }

    #endregion

    #region PaymentStatus

    [Theory]
    [InlineData("2026-08-09", RecurringPaymentStatus.Upcoming)]
    [InlineData("2026-08-10", RecurringPaymentStatus.Due)]
    [InlineData("2026-08-17", RecurringPaymentStatus.Due)]
    [InlineData("2026-08-18", RecurringPaymentStatus.Late)]
    [InlineData("2026-09-09", RecurringPaymentStatus.Late)]
    [InlineData("2026-09-10", RecurringPaymentStatus.Missed)]
    public async Task Payments_ShouldChangeStatusAsTimePasses(
        string today,
        RecurringPaymentStatus expected
    )
    {
        var helper = new TestHelper();
        var rule = AddRule(helper, AddAccount(helper));
        rule.StartDate = new DateOnly(2026, 8, 10);
        await helper.UserDataContext.SaveChangesAsync();
        var date = DateOnly.Parse(today);
        var service = CreateService(helper, date);

        var response = (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();
        var forecast = await service.ReadForecastAsync(helper.demoUser.Id, date);

        response
            .Payments.Should()
            .ContainSingle(payment => payment.DueDate == rule.StartDate)
            .Which.Status.Should()
            .Be(expected.ToString());
        var occurrences = forecast.Where(item => item.Date == rule.StartDate).ToList();
        if (expected == RecurringPaymentStatus.Missed)
        {
            occurrences.Should().BeEmpty();
        }
        else
        {
            var occurrence = occurrences.Should().ContainSingle().Subject;
            occurrence.Status.Should().Be(expected.ToString());
            occurrence.ExpectedDate.Should().Be(date > rule.StartDate ? date : rule.StartDate);
        }
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldCountALatePaymentOnlyInTheCurrentMonth()
    {
        var helper = new TestHelper();
        var rule = AddRule(helper, AddAccount(helper));
        rule.StartDate = new DateOnly(2026, 8, 20);
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 9, 2));

        (await ReadDatesAsync(7)).Should().BeEmpty();
        (await ReadDatesAsync(8)).Should().BeEmpty();
        (await ReadDatesAsync(9)).Should().Equal(rule.StartDate, new DateOnly(2026, 9, 20));
        (await ReadDatesAsync(10)).Should().Equal(new DateOnly(2026, 10, 20));

        async Task<IEnumerable<DateOnly>> ReadDatesAsync(int month) =>
            (
                await service.ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, month, 1))
            ).Select(occurrence => occurrence.Date);
    }

    [Fact]
    public async Task Payments_ShouldStopWaitingForTheFinalPaymentOfAnEndedRule()
    {
        var helper = new TestHelper();
        var rule = AddRule(helper, AddAccount(helper));
        rule.StartDate = new DateOnly(2026, 7, 10);
        rule.EndDate = new DateOnly(2026, 8, 15);
        await helper.UserDataContext.SaveChangesAsync();

        (await ReadForecastAsync(new DateOnly(2026, 9, 9)))
            .Should()
            .ContainSingle()
            .Which.Date.Should()
            .Be(new DateOnly(2026, 8, 10));
        (await ReadForecastAsync(new DateOnly(2026, 9, 10))).Should().BeEmpty();

        Task<IReadOnlyList<RecurringForecastOccurrenceResponse>> ReadForecastAsync(
            DateOnly today
        ) => CreateService(helper, today).ReadForecastAsync(helper.demoUser.Id, today);
    }

    [Fact]
    public async Task Payments_ShouldNotCallAnOldManualLinkLate()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.StartDate = new DateOnly(2026, 8, 1);
        // Linked by hand before link sources were recorded.
        AddTransaction(helper, account, new DateOnly(2026, 8, 12), 100, rule.ID);
        var service = CreateService(helper, new DateOnly(2026, 8, 20));

        var response = (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();

        response.Payments[0].Status.Should().Be(nameof(RecurringPaymentStatus.Paid));
        (await service.ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 8, 1)))
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldNotCountAnUnlinkedPaymentTwice()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 8, 3), 100);
        var service = CreateService(helper, new DateOnly(2026, 8, 20));

        var response = (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();
        var payment = response.Payments[0];

        payment.Status.Should().Be(nameof(RecurringPaymentStatus.Late));
        payment.HasUnlinkedMatch.Should().BeTrue();
        (await service.ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 8, 1)))
            .Should()
            .BeEmpty();
        transaction.RecurringRuleID.Should().BeNull("reading must not change anything");

        // Once the user says it is something else, the payment is late after all.
        await service.ExcludeTransactionsAsync(helper.demoUser.Id, rule.ID, [transaction.ID]);
        (await service.ReadForecastAsync(helper.demoUser.Id, new DateOnly(2026, 8, 1)))
            .Should()
            .ContainSingle();
    }

    [Fact]
    public async Task SkipPaymentAsync_ShouldSkipOnePaymentUntilUndone()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        var service = CreateService(helper, new DateOnly(2026, 8, 20));
        var late = new DateOnly(2026, 8, 1);
        var next = new DateOnly(2026, 9, 1);

        await service.SkipPaymentAsync(helper.demoUser.Id, rule.ID, late);
        await service.SkipPaymentAsync(helper.demoUser.Id, rule.ID, next);
        await service.SkipPaymentAsync(helper.demoUser.Id, rule.ID, next);

        var response = await ReadRuleAsync();
        response.NextOccurrenceDate.Should().Be(new DateOnly(2026, 10, 1));
        response
            .Payments.Select(payment => payment.Status)
            .Should()
            .Equal(
                nameof(RecurringPaymentStatus.Skipped),
                nameof(RecurringPaymentStatus.Skipped),
                nameof(RecurringPaymentStatus.Upcoming)
            );
        (await service.ReadForecastAsync(helper.demoUser.Id, late)).Should().BeEmpty();
        (await service.ReadForecastAsync(helper.demoUser.Id, next)).Should().BeEmpty();

        await service.UndoSkipPaymentAsync(helper.demoUser.Id, rule.ID, next);

        (await ReadRuleAsync()).NextOccurrenceDate.Should().Be(next);
        helper.UserDataContext.RecurringRuleSkips.Single().DueDate.Should().Be(late);

        // A payment that arrives anyway wins over the skip.
        AddTransaction(helper, account, late, 100, rule.ID);
        (await ReadRuleAsync()).Payments[0].Status.Should().Be(nameof(RecurringPaymentStatus.Paid));

        async Task<IRecurringRuleResponse> ReadRuleAsync() =>
            (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();
    }

    [Fact]
    public async Task SkipPaymentAsync_ShouldRejectPaymentsThatCannotBeSkipped()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100, rule.ID);
        var service = CreateService(helper, new DateOnly(2026, 8, 20));

        await AssertServiceException(
            () => service.SkipPaymentAsync(helper.demoUser.Id, rule.ID, new DateOnly(2026, 8, 2)),
            "RecurringPaymentNotScheduledError"
        );
        await AssertServiceException(
            () => service.SkipPaymentAsync(helper.demoUser.Id, rule.ID, new DateOnly(2026, 8, 1)),
            "RecurringPaymentAlreadyPaidError"
        );
        await AssertServiceException(
            () =>
                service.SkipPaymentAsync(
                    helper.demoUser.Id,
                    Guid.NewGuid(),
                    new DateOnly(2026, 9, 1)
                ),
            "RecurringRuleNotFoundError"
        );
        helper.UserDataContext.RecurringRuleSkips.Should().BeEmpty();
    }

    [Theory]
    [InlineData(RecurringCadenceUnitValues.Month, 1, "2026-08-20", "2026-10-01")]
    [InlineData(RecurringCadenceUnitValues.Year, 5, "2026-08-20", "2031-08-01")]
    [InlineData(RecurringCadenceUnitValues.Year, 9000, "2026-08-20", null)]
    public async Task NextOccurrence_ShouldSkipPaidDatesAndLookFarEnoughAhead(
        string unit,
        int interval,
        string today,
        string? expected
    )
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.Cadence = SerializeCadence(unit, interval);
        AddTransaction(helper, account, new DateOnly(2026, 8, 30), 100, rule.ID);
        var service = CreateService(helper, DateOnly.Parse(today));

        var response = (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();

        response.NextOccurrenceDate.Should().Be(expected is null ? null : DateOnly.Parse(expected));
    }

    [Fact]
    public async Task Transfers_ShouldBeTrackedButLeftOutOfTheForecast()
    {
        const string transfer = TransactionCategoriesConstants.TransferCategory;
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var transferRule = AddRule(helper, account, "Card Payment", transfer, "");
        var billRule = AddRule(helper, account, "Power Co");
        var service = CreateService(helper, new DateOnly(2026, 8, 2));

        var expected = await service.ReadExpectedPaymentsAsync(
            helper.demoUser.Id,
            new DateOnly(2026, 8, 1),
            new DateOnly(2026, 8, 31)
        );
        var forecast = await service.ReadForecastAsync(
            helper.demoUser.Id,
            new DateOnly(2026, 8, 1)
        );

        expected
            .Select(payment => payment.RuleID)
            .Should()
            .BeEquivalentTo([transferRule.ID, billRule.ID]);
        forecast.Should().ContainSingle().Which.RuleID.Should().Be(billRule.ID);

        (await MatchAsync("Card Payment", "Groceries"))
            .Should()
            .BeNull("ordinary spending never pays a transfer");
        (await MatchAsync("Card Payment", transfer)).Should().Be(transferRule.ID);
        (await MatchAsync("Power Co", transfer))
            .Should()
            .BeNull("a transfer never pays an ordinary bill");
        // Imported transactions often have no category yet.
        transferRule.Transactions.Clear();
        await helper.UserDataContext.SaveChangesAsync();
        (await MatchAsync("Card Payment", null)).Should().Be(transferRule.ID);

        async Task<Guid?> MatchAsync(string merchantName, string? category)
        {
            var transaction = AddTransaction(helper, account, new DateOnly(2026, 8, 2), 100);
            transaction.MerchantName = merchantName;
            transaction.Category = category;
            transaction.Subcategory = null;
            await helper.UserDataContext.SaveChangesAsync();
            await service.MatchTransactionAsync(helper.demoUser.Id, transaction);
            return transaction.RecurringRuleID;
        }
    }

    #endregion

    #region Preview

    [Fact]
    public async Task PreviewRecurringRuleAsync_ShouldAgreeWithTheCreatedRuleAndSaveNothing()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var source = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        AddTransaction(helper, account, new DateOnly(2026, 9, 2), 110);
        AddTransaction(helper, account, new DateOnly(2026, 10, 1), 130);
        // Too far from a due date to link without asking.
        var review = AddTransaction(helper, account, new DateOnly(2026, 11, 10), 105);
        var service = CreateService(helper, new DateOnly(2026, 11, 20));
        var request = new RecurringRulePreviewRequest
        {
            AccountID = account.ID,
            TransactionIDs = [source.ID],
            MerchantName = "Merchant",
            Cadence = RecurringCadenceSerializer.CreateDefault(),
            StartDate = source.Date,
            AmountMode = RecurringAmountModeValues.Automatic,
            Amount = 100,
        };

        var preview = await service.PreviewRecurringRuleAsync(helper.demoUser.Id, request);

        helper.UserDataContext.ChangeTracker.HasChanges().Should().BeFalse();
        helper.UserDataContext.RecurringRules.Should().BeEmpty();
        helper
            .UserDataContext.Transactions.Should()
            .OnlyContain(transaction => transaction.RecurringRuleID == null);
        preview.Matches.Where(match => match.IsClearMatch).Should().HaveCount(2);
        preview
            .Matches.Where(match => !match.IsClearMatch)
            .Should()
            .ContainSingle()
            .Which.TransactionID.Should()
            .Be(review.ID);

        await service.CreateRecurringRuleAsync(
            helper.demoUser.Id,
            request,
            request.TransactionIDs
        );
        var created = (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();

        created.MatchedTransactionCount.Should().Be(3);
        preview.EstimatedAmount.Should().Be(created.EstimatedAmount).And.Be(110);
        preview.SmallestAmount.Should().Be(created.SmallestAmount);
        preview.LargestAmount.Should().Be(created.LargestAmount);
        preview.IsRangeFromHistory.Should().BeTrue();
    }

    [Fact]
    public async Task PreviewRecurringRuleAsync_ShouldNotChangeAnExistingRule()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        var transaction = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 100);
        var service = CreateService(helper, new DateOnly(2026, 8, 20));
        var request = new RecurringRulePreviewRequest
        {
            ID = rule.ID,
            AccountID = account.ID,
            MerchantName = "Somebody Else",
            Cadence = RecurringCadenceSerializer.CreateDefault(),
            StartDate = rule.StartDate,
            Amount = 250,
        };

        var renamed = await service.PreviewRecurringRuleAsync(helper.demoUser.Id, request);
        request.MerchantName = "Merchant";
        request.Amount = 100;
        var unchanged = await service.PreviewRecurringRuleAsync(helper.demoUser.Id, request);

        renamed.Matches.Should().BeEmpty();
        renamed.EstimatedAmount.Should().Be(250);
        unchanged
            .Matches.Should()
            .ContainSingle()
            .Which.TransactionID.Should()
            .Be(transaction.ID);
        var saved = helper.UserDataContext.RecurringRules.Single();
        saved.MerchantName.Should().Be("Merchant");
        saved.Amount.Should().Be(100);
        helper.UserDataContext.Transactions.Single().RecurringRuleID.Should().BeNull();
    }

    [Fact]
    public async Task PreviewRecurringRuleAsync_ShouldRejectInvalidRules()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var service = CreateService(helper, new DateOnly(2026, 8, 20));

        await AssertServiceException(
            () => PreviewAsync(new() { AccountID = account.ID, Amount = 0 }),
            "RecurringRuleZeroAmountError"
        );
        await AssertServiceException(
            () => PreviewAsync(new() { AccountID = Guid.NewGuid(), Amount = 1 }),
            "RecurringRuleAccountNotFoundError"
        );
        await AssertServiceException(
            () =>
                PreviewAsync(
                    new()
                    {
                        ID = Guid.NewGuid(),
                        AccountID = account.ID,
                        Amount = 1,
                    }
                ),
            "RecurringRuleNotFoundError"
        );

        Task PreviewAsync(RecurringRulePreviewRequest request)
        {
            request.StartDate = new DateOnly(2026, 8, 1);
            return service.PreviewRecurringRuleAsync(helper.demoUser.Id, request);
        }
    }

    #endregion

    #region RecurringPage

    [Fact]
    public async Task ReadMonthPaymentsAsync_ShouldReturnEveryStatusWithActualAmounts()
    {
        const string transfer = TransactionCategoriesConstants.TransferCategory;
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var paidRule = AddRule(helper, account, "Paid", amount: -100);
        AddTransaction(helper, account, new DateOnly(2026, 8, 3), -120, paidRule.ID);
        var lateRule = AddRule(helper, account, "Late", amount: -50);
        var upcomingRule = AddRule(helper, account, "Upcoming", transfer, "", -75);
        upcomingRule.StartDate = new DateOnly(2026, 8, 25);
        AddRule(helper, account, "Inactive").IsActive = false;
        AddRule(helper, AddAccount(helper, "Hidden", true), "Hidden");
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 8, 20));

        var payments = await service.ReadMonthPaymentsAsync(helper.demoUser.Id);

        payments
            .Select(payment =>
                (
                    payment.RuleID,
                    payment.Status,
                    payment.Amount,
                    payment.PaidDate,
                    payment.IsOutsideBudgets
                )
            )
            .Should()
            .Equal(
                (lateRule.ID, nameof(RecurringPaymentStatus.Late), -50, null, false),
                (
                    paidRule.ID,
                    nameof(RecurringPaymentStatus.Paid),
                    -120,
                    new DateOnly(2026, 8, 3),
                    false
                ),
                (upcomingRule.ID, nameof(RecurringPaymentStatus.Upcoming), -75, null, true)
            );
    }

    [Theory]
    [InlineData("2026-09-05", null, false, true)]
    // The next payment is due, which makes this one missed.
    [InlineData("2026-09-28", null, false, true)]
    // Linking the transaction does not change which month the payment belongs to.
    [InlineData("2026-09-05", "2026-09-02", true, true)]
    [InlineData("2026-09-05", "2026-09-02", false, true)]
    [InlineData("2026-09-05", "2026-08-30", true, false)]
    [InlineData("2026-09-05", "2026-08-30", false, false)]
    [InlineData("2026-09-28", "2026-08-30", false, false)]
    public async Task ReadMonthPaymentsAsync_ShouldCarryOverPaymentsFromLastMonth(
        string today,
        string? paidDate,
        bool isLinked,
        bool expected
    )
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.StartDate = new DateOnly(2026, 7, 28);
        if (paidDate is not null)
        {
            AddTransaction(
                helper,
                account,
                DateOnly.Parse(paidDate),
                100,
                isLinked ? rule.ID : null
            );
        }
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, DateOnly.Parse(today));

        var payments = await service.ReadMonthPaymentsAsync(helper.demoUser.Id);

        var thisMonth = new DateOnly(2026, 9, 28);
        payments
            .Select(payment => payment.DueDate)
            .Should()
            .Equal(expected ? [new DateOnly(2026, 8, 28), thisMonth] : [thisMonth]);
    }

    [Fact]
    public async Task ReadMonthPaymentsAsync_ShouldOnlyReturnDueDatesOfTheChosenMonth()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        rule.StartDate = new DateOnly(2026, 7, 28);
        AddTransaction(helper, account, new DateOnly(2026, 8, 2), 90, rule.ID);
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 9, 5));

        (await ReadAsync(new DateOnly(2026, 6, 1))).Should().BeEmpty();
        (await ReadAsync(new DateOnly(2026, 7, 15)))
            .Should()
            .Equal((new DateOnly(2026, 7, 28), nameof(RecurringPaymentStatus.Paid), 90));
        // The payment due in August is still unpaid, but it is not due in September.
        (await ReadAsync(new DateOnly(2026, 9, 30)))
            .Should()
            .Equal((new DateOnly(2026, 9, 28), nameof(RecurringPaymentStatus.Upcoming), 100));

        async Task<IEnumerable<(DateOnly, string, decimal)>> ReadAsync(DateOnly month) =>
            (await service.ReadMonthPaymentsAsync(helper.demoUser.Id, month)).Select(payment =>
                (payment.DueDate, payment.Status, payment.Amount)
            );
    }

    [Theory]
    // Without a grace period, a monthly payment is on time for a week.
    [InlineData(null, 8, nameof(RecurringPaymentStatus.Due), null)]
    [InlineData(null, 9, nameof(RecurringPaymentStatus.Late), null)]
    [InlineData(0, 1, nameof(RecurringPaymentStatus.Due), null)]
    [InlineData(0, 2, nameof(RecurringPaymentStatus.Late), null)]
    [InlineData(20, 21, nameof(RecurringPaymentStatus.Due), "2026-08-21")]
    [InlineData(20, 22, nameof(RecurringPaymentStatus.Late), null)]
    public async Task ReadMonthPaymentsAsync_ShouldUseTheGracePeriod(
        int? gracePeriodDays,
        int today,
        string status,
        string? gracePeriodEndDate
    )
    {
        var helper = new TestHelper();
        var rule = AddRule(helper, AddAccount(helper));
        rule.StartDate = new DateOnly(2026, 8, 1);
        rule.GracePeriodDays = gracePeriodDays;
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 8, today));

        var payment = (await service.ReadMonthPaymentsAsync(helper.demoUser.Id)).Single();

        payment.Status.Should().Be(status);
        payment
            .GracePeriodEndDate.Should()
            .Be(gracePeriodEndDate is null ? null : DateOnly.Parse(gracePeriodEndDate));
    }

    [Theory]
    // Within the grace period, a payment is matched even when it is later than usual.
    [InlineData(null, "2026-08-13", false)]
    [InlineData(14, "2026-08-13", true)]
    [InlineData(14, "2026-08-16", false)]
    // A longer grace period never reaches payments closer to the next due date.
    [InlineData(25, "2026-08-20", false)]
    // It only applies after the due date.
    [InlineData(14, "2026-07-20", false)]
    // A short one does not stop payments from matching.
    [InlineData(0, "2026-08-06", true)]
    public async Task CreateRecurringRuleAsync_ShouldLinkPaymentsWithinTheGracePeriod(
        int? gracePeriodDays,
        string date,
        bool isLinked
    )
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var transaction = AddTransaction(helper, account, DateOnly.Parse(date), 100);
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, new DateOnly(2026, 8, 28));
        var request = CreateRequest(account.ID, merchantName: transaction.MerchantName);
        request.StartDate = new DateOnly(2026, 8, 1);
        request.Amount = 100;
        request.GracePeriodDays = gracePeriodDays;

        await service.CreateRecurringRuleAsync(helper.demoUser.Id, request);

        var rule = helper.UserDataContext.RecurringRules.Single();
        rule.GracePeriodDays.Should().Be(gracePeriodDays);
        transaction.RecurringRuleID.Should().Be(isLinked ? rule.ID : null);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(61)]
    public async Task CreateRecurringRuleAsync_ShouldRejectInvalidGracePeriods(int gracePeriodDays)
    {
        var helper = new TestHelper();
        var request = CreateRequest(AddAccount(helper).ID);
        request.GracePeriodDays = gracePeriodDays;
        var service = CreateService(helper, new DateOnly(2026, 8, 20));

        await AssertServiceException(
            () => service.CreateRecurringRuleAsync(helper.demoUser.Id, request),
            "RecurringRuleInvalidGracePeriodError [60]"
        );
    }

    [Fact]
    public async Task ReadPaymentCandidatesAsync_ShouldOnlyOfferTransactionsThatPayTheDueDate()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account, "Power Co", amount: -100);
        var otherRule = AddRule(helper, account, "Other", amount: -100);
        var dueDate = new DateOnly(2026, 9, 1);
        var service = CreateService(helper, new DateOnly(2026, 9, 28));
        var unrelated = AddTransaction(helper, account, new DateOnly(2026, 9, 2), -300);
        var renamed = AddTransaction(helper, account, new DateOnly(2026, 9, 14), -90);
        renamed.MerchantName = "POWER CO 123";
        AddTransaction(helper, account, new DateOnly(2026, 9, 27), -100);
        AddTransaction(helper, account, new DateOnly(2026, 8, 3), -100);
        AddTransaction(helper, account, dueDate, 100);
        AddTransaction(helper, account, dueDate, -100, otherRule.ID);
        AddTransaction(helper, account, dueDate, -100, deleted: DateTime.UtcNow);
        AddTransaction(helper, AddAccount(helper, "Savings"), dueDate, -100);
        await helper.UserDataContext.SaveChangesAsync();

        var candidates = await ReadCandidatesAsync(dueDate);

        candidates
            .Select(candidate => candidate.ID)
            .Should()
            .Equal(renamed.ID, unrelated.ID);
        foreach (var candidate in candidates)
        {
            await service.AssignTransactionsAsync(helper.demoUser.Id, rule.ID, [candidate.ID]);
            var payments = await service.ReadMonthPaymentsAsync(helper.demoUser.Id);
            payments
                .Single(payment => payment.RuleID == rule.ID && payment.DueDate == dueDate)
                .Amount.Should()
                .Be(candidate.Amount);
            await service.UnassignTransactionAsync(helper.demoUser.Id, candidate.ID);
        }

        await AssertServiceException(
            () => ReadCandidatesAsync(dueDate.AddDays(1)),
            "RecurringPaymentNotScheduledError"
        );

        Task<IReadOnlyList<RecurringRuleTransactionResponse>> ReadCandidatesAsync(DateOnly date) =>
            service.ReadPaymentCandidatesAsync(helper.demoUser.Id, rule.ID, date);
    }

    [Fact]
    public async Task ReadTransactionsAsync_ShouldReturnLinkedTransactionsNewestFirst()
    {
        var helper = new TestHelper();
        var account = AddAccount(helper);
        var rule = AddRule(helper, account);
        var older = AddTransaction(helper, account, new DateOnly(2026, 8, 1), 90, rule.ID);
        var newer = AddTransaction(helper, account, new DateOnly(2026, 9, 1), 110, rule.ID);
        AddTransaction(helper, account, new DateOnly(2026, 9, 1), 100);
        AddTransaction(
            helper,
            account,
            new DateOnly(2026, 9, 2),
            100,
            rule.ID,
            deleted: DateTime.UtcNow
        );
        var service = CreateService(helper, new DateOnly(2026, 9, 5));

        var transactions = await service.ReadTransactionsAsync(helper.demoUser.Id, rule.ID);
        var response = (await service.ReadRecurringRulesAsync(helper.demoUser.Id)).Single();

        transactions.Select(transaction => transaction.ID).Should().Equal(newer.ID, older.ID);
        response.MatchedTransactionCount.Should().Be(transactions.Count);
        await AssertServiceException(
            () => service.ReadTransactionsAsync(helper.demoUser.Id, Guid.NewGuid()),
            "RecurringRuleNotFoundError"
        );
    }

    #endregion

    private static RecurringRuleService CreateService(TestHelper helper, DateOnly today)
    {
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);

        return new RecurringRuleService(
            Mock.Of<ILogger<IRecurringRuleService>>(),
            helper.UserDataContext,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
    }

    private static RecurringRuleCreateRequest CreateRequest(
        Guid accountID,
        string merchantName = "Merchant",
        decimal amount = 100,
        DateOnly? endDate = null
    ) =>
        new()
        {
            AccountID = accountID,
            MerchantName = merchantName,
            Category = "Category",
            Subcategory = "Subcategory",
            Cadence = new()
            {
                Version = 1,
                Unit = RecurringCadenceUnitValues.Month,
                Interval = 1,
            },
            StartDate = new DateOnly(2026, 8, 1),
            EndDate = endDate,
            IsActive = true,
            AmountMode = RecurringAmountModeValues.Fixed,
            Amount = amount,
        };

    private static async Task AssertServiceException(Func<Task> action, string message)
    {
        var exception = await Assert.ThrowsAsync<BudgetBoardServiceException>(action);
        exception.Message.Should().Be(message);
    }

    private static Account AddAccount(
        TestHelper helper,
        string name = "Checking",
        bool hideTransactions = false
    )
    {
        var account = new Account
        {
            Name = name,
            InstitutionID = Guid.NewGuid(),
            Type = "checking",
            HideTransactions = hideTransactions,
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();
        return account;
    }

    private static Transaction AddTransaction(
        TestHelper helper,
        Account account,
        DateOnly date,
        decimal amount,
        Guid? recurringRuleID = null,
        DateTime? deleted = null
    )
    {
        var transaction = new Transaction
        {
            Amount = amount,
            Date = date,
            MerchantName = "Merchant",
            Category = "Category",
            Subcategory = "Subcategory",
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
            RecurringRuleID = recurringRuleID,
            Deleted = deleted,
        };
        helper.UserDataContext.Transactions.Add(transaction);
        helper.UserDataContext.SaveChanges();
        return transaction;
    }

    private static RecurringRule AddRule(
        TestHelper helper,
        Account account,
        string merchantName = "Merchant",
        string category = "Category",
        string subcategory = "Subcategory",
        decimal amount = 100
    )
    {
        var rule = new RecurringRule
        {
            UserID = helper.demoUser.Id,
            AccountID = account.ID,
            Account = account,
            MerchantName = merchantName,
            Category = category,
            Subcategory = subcategory,
            Cadence = RecurringCadenceSerializer.Serialize(
                new()
                {
                    Version = 1,
                    Unit = RecurringCadenceUnitValues.Month,
                    Interval = 1,
                },
                ResponseLocalizer
            ),
            StartDate = new DateOnly(2026, 8, 1),
            IsActive = true,
            AmountMode = RecurringAmountMode.Fixed,
            Amount = amount,
        };
        helper.UserDataContext.RecurringRules.Add(rule);
        helper.UserDataContext.SaveChanges();
        return rule;
    }

    private static RecurringRule CreateRule(
        string unit,
        int interval,
        DateOnly startDate,
        string? mode = null
    ) =>
        new()
        {
            UserID = Guid.NewGuid(),
            AccountID = Guid.NewGuid(),
            Cadence = RecurringCadenceSerializer.Serialize(
                new RecurringCadence
                {
                    Version = 1,
                    Unit = unit,
                    Interval = interval,
                    Mode = mode,
                },
                ResponseLocalizer
            ),
            StartDate = startDate,
            IsActive = true,
            Amount = 100,
        };
}
