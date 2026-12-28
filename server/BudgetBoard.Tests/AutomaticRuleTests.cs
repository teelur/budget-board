using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.IntegrationTests.Helpers;
using BudgetBoard.Service;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class AutomaticRuleTests
{
    #region CreateAutomaticRuleAsync
    [Fact]
    public async Task CreateAutomaticRuleAsync_WhenRuleIsValid_CreatesRule()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var rule = new AutomaticRuleCreateRequest
        {
            Conditions =
            [
                new RuleParameterCreateRequest
                {
                    Field = "Description",
                    Operator = "matches",
                    Value = ".*test.*",
                },
            ],

            Actions =
            [
                new RuleParameterCreateRequest
                {
                    Field = "Category",
                    Operator = "set",
                    Value = TransactionCategoriesConstants
                        .DefaultTransactionCategories.First()
                        .Value,
                },
            ],
        };

        // Act
        await automaticRuleService.CreateAutomaticRuleAsync(helper.demoUser.Id, rule);

        // Assert
        var createdRule = helper.demoUser.AutomaticRules.First();
        createdRule.Should().NotBeNull();

        var createdConditions = createdRule.Conditions;
        createdConditions.Should().HaveCount(1);
        var condition = createdConditions.First();
        condition.Field.Should().Be("Description");
        condition.Operator.Should().Be("matches");
        condition.Value.Should().Be(".*test.*");

        var createdActions = createdRule.Actions;
        createdActions.Should().HaveCount(1);
        var action = createdActions.First();
        action.Field.Should().Be("Category");
        action.Operator.Should().Be("set");
        action
            .Value.Should()
            .Be(TransactionCategoriesConstants.DefaultTransactionCategories.First().Value);
    }

    [Fact]
    public async Task CreateAutomaticRuleAsync_WhenConditionsAreEmpty_ShouldThrowNoConditionsCreateError()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var rule = new AutomaticRuleCreateRequest
        {
            Conditions = [],
            Actions =
            [
                new RuleParameterCreateRequest
                {
                    Field = "Category",
                    Operator = "set",
                    Value = TransactionCategoriesConstants
                        .DefaultTransactionCategories.First()
                        .Value,
                },
            ],
        };
        // Act
        Func<Task> act = async () =>
            await automaticRuleService.CreateAutomaticRuleAsync(helper.demoUser.Id, rule);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("NoConditionsCreateError");
    }

    [Fact]
    public async Task CreateAutomaticRuleAsync_WhenActionsAreEmpty_ShouldThrowNoActionsCreateError()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var rule = new AutomaticRuleCreateRequest
        {
            Conditions =
            [
                new RuleParameterCreateRequest
                {
                    Field = "Description",
                    Operator = "matches",
                    Value = ".*test.*",
                },
            ],
            Actions = [],
        };

        // Act
        Func<Task> act = async () =>
            await automaticRuleService.CreateAutomaticRuleAsync(helper.demoUser.Id, rule);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("NoActionsCreateError");
    }

    [Fact]
    public async Task CreateAutomaticRuleAsync_InvalidTagAction_DoesNotPersistRule()
    {
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var rule = new AutomaticRuleCreateRequest
        {
            Conditions =
            [
                new RuleParameterCreateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Merchant,
                    Operator = AutomaticRuleConstants.ConditionalOperators.EqualsString,
                    Value = "Test Merchant",
                },
            ],
            Actions =
            [
                new RuleParameterCreateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Tags,
                    Operator = AutomaticRuleConstants.ActionOperators.Add,
                    Value = "work,important",
                },
            ],
        };

        Func<Task> act = async () =>
            await automaticRuleService.CreateAutomaticRuleAsync(helper.demoUser.Id, rule);

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutomaticRuleInvalidTagsError");
        helper.UserDataContext.AutomaticRules.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAutomaticRuleAsync_NewActions_RoundTripThroughRuleResponse()
    {
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var actions = new[]
        {
            new RuleParameterCreateRequest
            {
                Field = AutomaticRuleConstants.TransactionFields.Amount,
                Operator = AutomaticRuleConstants.ActionOperators.Set,
                Value = "amount + 1.25",
            },
            new RuleParameterCreateRequest
            {
                Field = AutomaticRuleConstants.TransactionFields.Note,
                Operator = AutomaticRuleConstants.ActionOperators.Set,
                Value = "Added by a rule",
            },
            new RuleParameterCreateRequest
            {
                Field = AutomaticRuleConstants.TransactionFields.Tags,
                Operator = AutomaticRuleConstants.ActionOperators.Add,
                Value = "[\"rule\", \"review\"]",
            },
        };
        var rule = new AutomaticRuleCreateRequest
        {
            Conditions =
            [
                new RuleParameterCreateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Merchant,
                    Operator = AutomaticRuleConstants.ConditionalOperators.EqualsString,
                    Value = "Test Merchant",
                },
            ],
            Actions = actions,
        };

        await automaticRuleService.CreateAutomaticRuleAsync(helper.demoUser.Id, rule);

        var response = (
            await automaticRuleService.ReadAutomaticRulesAsync(helper.demoUser.Id)
        ).Single();
        response
            .Actions.Select(action => new
            {
                action.Field,
                action.Operator,
                action.Value,
            })
            .Should()
            .BeEquivalentTo(
                actions.Select(action => new
                {
                    action.Field,
                    action.Operator,
                    action.Value,
                }),
                options => options.WithStrictOrdering()
            );
    }

    [Fact]
    public async Task CreateAutomaticRuleAsync_InvalidAmountExpression_DoesNotPersistRule()
    {
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var rule = new AutomaticRuleCreateRequest
        {
            Conditions =
            [
                new RuleParameterCreateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Merchant,
                    Operator = AutomaticRuleConstants.ConditionalOperators.EqualsString,
                    Value = "Test Merchant",
                },
            ],
            Actions =
            [
                new RuleParameterCreateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Amount,
                    Operator = AutomaticRuleConstants.ActionOperators.Set,
                    Value = "amount +",
                },
            ],
        };

        Func<Task> act = async () =>
            await automaticRuleService.CreateAutomaticRuleAsync(helper.demoUser.Id, rule);

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutomaticRuleInvalidAmountExpressionError*");
        helper.UserDataContext.AutomaticRules.Should().BeEmpty();
    }
    #endregion

    #region ReadAutomaticRulesAsync
    [Fact]
    public async Task ReadAutomaticRulesAsync_WhenCalled_ReturnsRules()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var automaticRuleFaker = new AutomaticRuleFaker(helper.demoUser.Id);
        var demoRules = automaticRuleFaker.Generate(5);

        helper.UserDataContext.AutomaticRules.AddRange(demoRules);
        helper.UserDataContext.SaveChanges();

        // Act
        var readRules = await automaticRuleService.ReadAutomaticRulesAsync(helper.demoUser.Id);

        // Assert
        readRules.Should().HaveCount(5);
        foreach (var demoRule in demoRules)
        {
            var readRule = readRules.SingleOrDefault(r => r.ID == demoRule.ID);
            readRule.Should().NotBeNull();
            readRule.Conditions.Should().HaveCount(demoRule.Conditions.Count);
            readRule
                .Conditions.Should()
                .BeEquivalentTo(
                    demoRule.Conditions.Select(c => new RuleParameterResponse(c)),
                    options => options.WithStrictOrdering()
                );
            readRule.Actions.Should().HaveCount(demoRule.Actions.Count);
            readRule
                .Actions.Should()
                .BeEquivalentTo(
                    demoRule.Actions.Select(a => new RuleParameterResponse(a)),
                    options => options.WithStrictOrdering()
                );
        }
    }
    #endregion

    #region UpdateAutomaticRuleAsync
    [Fact]
    public async Task UpdateAutomaticRuleAsync_WhenValidData_ShouldUpdateRule()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var automaticRuleFaker = new AutomaticRuleFaker(helper.demoUser.Id);
        var demoRule = automaticRuleFaker.Generate();

        helper.UserDataContext.AutomaticRules.Add(demoRule);
        helper.UserDataContext.SaveChanges();

        var createdRuleId = helper.demoUser.AutomaticRules.First().ID;
        var updatedRule = new AutomaticRuleUpdateRequest
        {
            ID = createdRuleId,
            Conditions =
            [
                new RuleParameterUpdateRequest
                {
                    Field = "Amount",
                    Operator = "greater_than",
                    Value = "100",
                },
            ],
            Actions =
            [
                new RuleParameterUpdateRequest
                {
                    Field = "Category",
                    Operator = "set",
                    Value = TransactionCategoriesConstants
                        .DefaultTransactionCategories.Last()
                        .Value,
                },
            ],
        };

        // Act
        await automaticRuleService.UpdateAutomaticRuleAsync(helper.demoUser.Id, updatedRule);

        // Assert
        var updatedRuleFromDb = helper.demoUser.AutomaticRules.First(r => r.ID == createdRuleId);
        updatedRuleFromDb.Conditions.Should().HaveCount(1);
        updatedRuleFromDb.Conditions.First().Field.Should().Be("Amount");
        updatedRuleFromDb.Actions.Should().HaveCount(1);
        updatedRuleFromDb
            .Actions.First()
            .Value.Should()
            .Be(TransactionCategoriesConstants.DefaultTransactionCategories.Last().Value);
    }

    [Fact]
    public async Task UpdateAutomaticRuleAsync_WhenRuleDoesNotExist_ThrowsAutomaticRuleNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var updatedRule = new AutomaticRuleUpdateRequest
        {
            ID = Guid.NewGuid(), // Non-existent rule ID
            Conditions =
            [
                new RuleParameterUpdateRequest
                {
                    Field = "Amount",
                    Operator = "greater_than",
                    Value = "100",
                },
            ],
            Actions =
            [
                new RuleParameterUpdateRequest
                {
                    Field = "Category",
                    Operator = "set",
                    Value = TransactionCategoriesConstants
                        .DefaultTransactionCategories.Last()
                        .Value,
                },
            ],
        };

        // Act
        Func<Task> act = async () =>
            await automaticRuleService.UpdateAutomaticRuleAsync(helper.demoUser.Id, updatedRule);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutomaticRuleNotFoundError");
    }

    [Fact]
    public async Task UpdateAutomaticRuleAsync_WhenConditionsAreEmpty_ShouldNotUpdateConditions()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var automaticRuleFaker = new AutomaticRuleFaker(helper.demoUser.Id);
        var demoRule = automaticRuleFaker.Generate();

        helper.UserDataContext.AutomaticRules.Add(demoRule);
        helper.UserDataContext.SaveChanges();

        var createdRuleId = helper.demoUser.AutomaticRules.First().ID;
        var updatedRule = new AutomaticRuleUpdateRequest
        {
            ID = createdRuleId,
            Conditions = [], // Empty conditions
            Actions =
            [
                new RuleParameterUpdateRequest
                {
                    Field = "Category",
                    Operator = "set",
                    Value = TransactionCategoriesConstants
                        .DefaultTransactionCategories.Last()
                        .Value,
                },
            ],
        };

        // Act
        await automaticRuleService.UpdateAutomaticRuleAsync(helper.demoUser.Id, updatedRule);

        // Assert
        var updatedRuleFromDb = helper.demoUser.AutomaticRules.First(r => r.ID == createdRuleId);
        updatedRuleFromDb.Conditions.Should().HaveCount(demoRule.Conditions.Count); // Should remain unchanged
    }

    [Fact]
    public async Task UpdateAutomaticRuleAsync_WhenActionsAreEmpty_ShouldNotUpdateActions()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var automaticRuleFaker = new AutomaticRuleFaker(helper.demoUser.Id);
        var demoRule = automaticRuleFaker.Generate();

        helper.UserDataContext.AutomaticRules.Add(demoRule);
        helper.UserDataContext.SaveChanges();

        var createdRuleId = helper.demoUser.AutomaticRules.First().ID;
        var updatedRule = new AutomaticRuleUpdateRequest
        {
            ID = createdRuleId,
            Conditions =
            [
                new RuleParameterUpdateRequest
                {
                    Field = "Amount",
                    Operator = "greater_than",
                    Value = "100",
                },
            ],
            Actions = [], // Empty actions
        };

        // Act
        await automaticRuleService.UpdateAutomaticRuleAsync(helper.demoUser.Id, updatedRule);

        // Assert
        var updatedRuleFromDb = helper.demoUser.AutomaticRules.First(r => r.ID == createdRuleId);
        updatedRuleFromDb.Actions.Should().HaveCount(demoRule.Actions.Count); // Should remain unchanged
    }

    [Fact]
    public async Task UpdateAutomaticRuleAsync_InvalidTagAction_PreservesExistingActions()
    {
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var demoRule = new AutomaticRuleFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.AutomaticRules.Add(demoRule);
        helper.UserDataContext.SaveChanges();
        var originalActions = demoRule
            .Actions.Select(action => new
            {
                action.Field,
                action.Operator,
                action.Value,
            })
            .ToList();

        var updatedRule = new AutomaticRuleUpdateRequest
        {
            ID = demoRule.ID,
            Actions =
            [
                new RuleParameterUpdateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Tags,
                    Operator = AutomaticRuleConstants.ActionOperators.Add,
                    Value = "not-json",
                },
            ],
        };

        Func<Task> act = async () =>
            await automaticRuleService.UpdateAutomaticRuleAsync(helper.demoUser.Id, updatedRule);

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutomaticRuleInvalidTagsError");
        var persistedRule = helper.UserDataContext.AutomaticRules.Single();
        persistedRule
            .Actions.Select(action => new
            {
                action.Field,
                action.Operator,
                action.Value,
            })
            .Should()
            .BeEquivalentTo(originalActions, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task UpdateAutomaticRuleAsync_InvalidAmountExpression_PreservesExistingActions()
    {
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var demoRule = new AutomaticRuleFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.AutomaticRules.Add(demoRule);
        helper.UserDataContext.SaveChanges();
        var originalActions = demoRule
            .Actions.Select(action => new
            {
                action.Field,
                action.Operator,
                action.Value,
            })
            .ToList();
        var updatedRule = new AutomaticRuleUpdateRequest
        {
            ID = demoRule.ID,
            Actions =
            [
                new RuleParameterUpdateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Amount,
                    Operator = AutomaticRuleConstants.ActionOperators.Set,
                    Value = "amount +",
                },
            ],
        };

        Func<Task> act = async () =>
            await automaticRuleService.UpdateAutomaticRuleAsync(helper.demoUser.Id, updatedRule);

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutomaticRuleInvalidAmountExpressionError*");
        helper
            .UserDataContext.AutomaticRules.Single()
            .Actions.Select(action => new
            {
                action.Field,
                action.Operator,
                action.Value,
            })
            .Should()
            .BeEquivalentTo(originalActions, options => options.WithStrictOrdering());
    }
    #endregion

    #region DeleteAutomaticRuleAsync
    [Fact]
    public async Task DeleteAutomaticRuleAsync_WhenRuleExists_DeletesRule()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var automaticRuleFaker = new AutomaticRuleFaker(helper.demoUser.Id);
        var demoRule = automaticRuleFaker.Generate();

        helper.UserDataContext.AutomaticRules.Add(demoRule);
        helper.UserDataContext.SaveChanges();

        // Act
        await automaticRuleService.DeleteAutomaticRuleAsync(helper.demoUser.Id, demoRule.ID);

        // Assert
        helper.demoUser.AutomaticRules.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteAutomaticRuleAsync_WhenRuleDoesNotExist_ThrowsAutomaticRuleNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            Mock.Of<ITransactionService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        Func<Task> act = async () =>
            await automaticRuleService.DeleteAutomaticRuleAsync(
                helper.demoUser.Id,
                Guid.NewGuid() // Non-existent rule ID
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutomaticRuleNotFoundError");
    }
    #endregion

    #region RunOneOffAutomaticRuleAsync
    [Fact]
    public async Task RunOneOffAutomaticRuleAsync_WhenDeletedTransactionsOrHiddenAccount_ShouldNotUpdateThoseTransactions()
    {
        // Arrange
        var helper = new TestHelper();

        var transactionServiceMock = new Mock<ITransactionService>();
        transactionServiceMock
            .Setup(ts =>
                ts.UpdateTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IEnumerable<ITransactionUpdateRequest>>()
                )
            )
            .Returns(Task.CompletedTask);

        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            transactionServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        var transaction = new TransactionFaker([account.ID]).Generate();
        transaction.MerchantName = "This is a test merchant";
        transaction.Deleted = DateTime.UtcNow;

        var hiddenAccount = new AccountFaker(helper.demoUser.Id).Generate();
        hiddenAccount.HideTransactions = true;
        var hiddenTransaction = new TransactionFaker([hiddenAccount.ID]).Generate();
        hiddenTransaction.MerchantName = "This is a test merchant";

        helper.UserDataContext.Accounts.AddRange(account, hiddenAccount);
        helper.UserDataContext.Transactions.AddRange(transaction, hiddenTransaction);

        helper.UserDataContext.SaveChanges();

        var rule = new AutomaticRuleCreateRequest
        {
            Conditions =
            [
                new RuleParameterCreateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Merchant,
                    Operator = AutomaticRuleConstants.ConditionalOperators.Contains,
                    Value = "test",
                },
            ],
            Actions =
            [
                new RuleParameterCreateRequest
                {
                    Field = AutomaticRuleConstants.TransactionFields.Category,
                    Operator = AutomaticRuleConstants.ActionOperators.Set,
                    Value = TransactionCategoriesConstants
                        .DefaultTransactionCategories.First()
                        .Value,
                },
            ],
        };

        // Act
        await automaticRuleService.RunOneOffAutomaticRuleAsync(helper.demoUser.Id, rule);

        // Assert
        transactionServiceMock.Verify(
            ts =>
                ts.UpdateTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IEnumerable<ITransactionUpdateRequest>>()
                ),
            Times.Never
        );
    }
    #endregion

    #region RunSavedAutomaticRulesAsync
    [Fact]
    public async Task RunSavedAutomaticRulesAsync_WhenCalled_ShouldRunAllRules()
    {
        // Arrange
        var helper = new TestHelper();

        var transactionServiceMock = new Mock<ITransactionService>();
        transactionServiceMock
            .Setup(ts =>
                ts.UpdateTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IEnumerable<ITransactionUpdateRequest>>()
                )
            )
            .Returns(Task.CompletedTask);

        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            transactionServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        var transaction = new TransactionFaker([account.ID]).Generate();
        transaction.MerchantName = "This is a test merchant";

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.Add(transaction);
        helper.UserDataContext.SaveChanges();

        var automaticRule = new AutomaticRule()
        {
            ID = Guid.NewGuid(),
            UserID = helper.demoUser.Id,
            Conditions =
            [
                new RuleCondition
                {
                    ID = Guid.NewGuid(),
                    RuleID = Guid.NewGuid(),
                    Field = AutomaticRuleConstants.TransactionFields.Merchant,
                    Operator = AutomaticRuleConstants.ConditionalOperators.Contains,
                    Value = "test",
                },
            ],
            Actions =
            [
                new RuleAction
                {
                    ID = Guid.NewGuid(),
                    RuleID = Guid.NewGuid(),
                    Field = AutomaticRuleConstants.TransactionFields.Category,
                    Operator = AutomaticRuleConstants.ActionOperators.Set,
                    Value = TransactionCategoriesConstants
                        .DefaultTransactionCategories.First()
                        .Value,
                },
            ],
        };

        helper.UserDataContext.AutomaticRules.Add(automaticRule);
        helper.UserDataContext.SaveChanges();

        // Act
        await automaticRuleService.RunSavedAutomaticRulesAsync(helper.demoUser.Id);

        // Assert
        transactionServiceMock.Verify(
            ts =>
                ts.UpdateTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IEnumerable<ITransactionUpdateRequest>>()
                ),
            Times.AtLeastOnce
        );
    }

    [Fact]
    public async Task RunSavedAutomaticRulesAsync_WhenARuleFails_ShouldRunRemainingRules()
    {
        // Arrange
        var helper = new TestHelper();

        var transactionServiceMock = new Mock<ITransactionService>();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            transactionServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        var transaction = new TransactionFaker([account.ID]).Generate();
        transaction.MerchantName = "This is a test merchant";

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.Add(transaction);

        AutomaticRule CreateRule(string conditionOperator, string value) =>
            new()
            {
                ID = Guid.NewGuid(),
                UserID = helper.demoUser.Id,
                Conditions =
                [
                    new RuleCondition
                    {
                        RuleID = Guid.NewGuid(),
                        Field = AutomaticRuleConstants.TransactionFields.Merchant,
                        Operator = conditionOperator,
                        Value = value,
                    },
                ],
                Actions =
                [
                    new RuleAction
                    {
                        RuleID = Guid.NewGuid(),
                        Field = AutomaticRuleConstants.TransactionFields.Category,
                        Operator = AutomaticRuleConstants.ActionOperators.Set,
                        Value = TransactionCategoriesConstants
                            .DefaultTransactionCategories.First()
                            .Value,
                    },
                ],
            };

        // A lookahead is not supported by the non-backtracking engine, but rules saved
        // before that restriction may still contain one.
        helper.UserDataContext.AutomaticRules.Add(
            CreateRule(AutomaticRuleConstants.ConditionalOperators.MatchesRegex, "(?!AMZN).*")
        );
        helper.UserDataContext.AutomaticRules.Add(
            CreateRule(AutomaticRuleConstants.ConditionalOperators.Contains, "test")
        );
        helper.UserDataContext.SaveChanges();

        // Act
        await automaticRuleService.RunSavedAutomaticRulesAsync(helper.demoUser.Id);

        // Assert
        transactionServiceMock.Verify(
            ts =>
                ts.UpdateTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IEnumerable<ITransactionUpdateRequest>>()
                ),
            Times.Once
        );
    }
    #endregion
}
