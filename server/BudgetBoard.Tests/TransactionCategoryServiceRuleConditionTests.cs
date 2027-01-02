using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class TransactionCategoryServiceRuleConditionTests
{
    private const string Is = "is";
    private const string IsNot = "isNot";

    [Fact]
    public async Task UpdateTransactionCategoryAsync_WhenRenamed_ShouldRenameCategoryConditions()
    {
        // Arrange
        var helper = new TestHelper();
        var category = AddCategory(helper, "Coffee");
        var rule = AddRule(helper, IsNot, "coffee");
        var merchantCondition = new RuleCondition
        {
            Field = AutomaticRuleConstants.TransactionFields.Merchant,
            Operator = AutomaticRuleConstants.ConditionalOperators.Contains,
            Value = "Coffee",
            RuleID = rule.ID,
        };
        helper.UserDataContext.RuleConditions.Add(merchantCondition);
        helper.UserDataContext.SaveChanges();

        // Act
        await CreateService(helper)
            .UpdateTransactionCategoryAsync(
                helper.demoUser.Id,
                new TransactionCategoryUpdateRequest
                {
                    ID = category.ID,
                    Value = "Cafes",
                    Parent = category.Parent,
                    CategoryType = category.CategoryType,
                }
            );

        // Assert
        helper
            .UserDataContext.RuleConditions.AsNoTracking()
            .Select(c => c.Value)
            .Should()
            .BeEquivalentTo("Cafes", "Coffee");
        merchantCondition.Value.Should().Be("Coffee");
    }

    public enum Removal
    {
        Delete,
        DeleteParent,
        MergeIntoParent,
        MergeTopLevel,
        TurnOffBuiltIns,
    }

    public static TheoryData<Removal, string> Removals()
    {
        var data = new TheoryData<Removal, string>();
        foreach (var removal in Enum.GetValues<Removal>())
        {
            data.Add(removal, Is);
            data.Add(removal, IsNot);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Removals))]
    public async Task RunSavedAutomaticRulesAsync_WhenConditionCategoryRemoved_ShouldKeepAndSkipRule(
        Removal removal,
        string conditionOperator
    )
    {
        // Arrange
        var helper = new TestHelper();
        var removedValue = await RemoveCategoryUsedInCondition(helper, removal, conditionOperator);

        // Without the skip, "is" would match the first transaction and "is not" the second.
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        account.HideTransactions = false;
        var transactions = new TransactionFaker([account.ID]).Generate(2);
        transactions[0].Category = removedValue;
        transactions[0].Subcategory = removedValue;
        transactions[1].Category = null;
        transactions[1].Subcategory = null;
        transactions.ForEach(t => t.Deleted = null);
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.AddRange(transactions);
        helper.UserDataContext.SaveChanges();

        var transactionService = new Mock<ITransactionService>();
        var automaticRuleService = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            transactionService.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        await automaticRuleService.RunSavedAutomaticRulesAsync(helper.demoUser.Id);

        // Assert
        transactionService.VerifyNoOtherCalls();
        helper
            .UserDataContext.RuleConditions.AsNoTracking()
            .Should()
            .ContainSingle()
            .Which.Value.Should()
            .Be(removedValue);
    }

    private static async Task<string> RemoveCategoryUsedInCondition(
        TestHelper helper,
        Removal removal,
        string conditionOperator
    )
    {
        var service = CreateService(helper);
        var userId = helper.demoUser.Id;

        if (removal == Removal.TurnOffBuiltIns)
        {
            var builtIn = TransactionCategoriesConstants.DefaultTransactionCategories.First().Value;
            AddRule(helper, conditionOperator, builtIn);
            await service.ClearBuiltInTransactionCategoryReferencesAsync(userId);
            helper.UserDataContext.UserSettings.Add(
                new UserSettings { UserID = userId, DisableBuiltInTransactionCategories = true }
            );
            await helper.UserDataContext.SaveChangesAsync();
            return builtIn;
        }

        var parent = AddCategory(helper, "Drinks");
        var child = AddCategory(helper, "Coffee", parent.Value);
        var topLevel = AddCategory(helper, "Podcasts");
        var used = removal == Removal.MergeTopLevel ? topLevel : child;
        AddRule(helper, conditionOperator, used.Value);

        await (
            removal switch
            {
                Removal.Delete => service.DeleteTransactionCategoryAsync(userId, child.ID),
                Removal.DeleteParent => service.DeleteTransactionCategoryAsync(userId, parent.ID),
                _ => service.DeleteTransactionCategoryIntoParentAsync(userId, used.ID),
            }
        );

        return used.Value;
    }

    private static TransactionCategoryService CreateService(TestHelper helper) =>
        new(
            Mock.Of<ILogger<ITransactionCategoryService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

    private static Category AddCategory(TestHelper helper, string value, string parent = "")
    {
        var category = new TransactionCategoryFaker(helper.demoUser.Id).Generate();
        category.Value = value;
        category.Parent = parent;

        helper.UserDataContext.TransactionCategories.Add(category);
        helper.UserDataContext.SaveChanges();

        return category;
    }

    private static AutomaticRule AddRule(
        TestHelper helper,
        string conditionOperator,
        string categoryValue
    )
    {
        var rule = new AutomaticRule { UserID = helper.demoUser.Id };
        rule.Conditions.Add(
            new RuleCondition
            {
                Field = AutomaticRuleConstants.TransactionFields.Category,
                Operator = conditionOperator,
                Value = categoryValue,
                RuleID = rule.ID,
            }
        );
        rule.Actions.Add(
            new RuleAction
            {
                Field = AutomaticRuleConstants.TransactionFields.Merchant,
                Operator = AutomaticRuleConstants.ActionOperators.Set,
                Value = "Renamed merchant",
                RuleID = rule.ID,
            }
        );

        helper.UserDataContext.AutomaticRules.Add(rule);
        helper.UserDataContext.SaveChanges();

        return rule;
    }
}
