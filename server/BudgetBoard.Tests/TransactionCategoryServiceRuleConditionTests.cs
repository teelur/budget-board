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

    [Theory]
    [InlineData(Is)]
    [InlineData(IsNot)]
    public async Task DeleteTransactionCategoryAsync_WhenUsedInCondition_ShouldRemoveRule(
        string conditionOperator
    )
    {
        // Arrange
        var helper = new TestHelper();
        var category = AddCategory(helper, "Coffee");
        AddRule(helper, conditionOperator, "coffee");
        var unrelatedRule = AddRule(helper, Is, "Groceries");

        // Act
        await CreateService(helper).DeleteTransactionCategoryAsync(helper.demoUser.Id, category.ID);

        // Assert
        helper.UserDataContext.AutomaticRules.Should().Equal(unrelatedRule);
        helper.UserDataContext.RuleConditions.Should().ContainSingle();
        helper.UserDataContext.RuleActions.Should().ContainSingle();
    }

    [Fact]
    public async Task DeleteTransactionCategoryAsync_WhenChildUsedInCondition_ShouldRemoveRule()
    {
        // Arrange
        var helper = new TestHelper();
        var parent = AddCategory(helper, "Drinks");
        AddCategory(helper, "Coffee", parent.Value);
        AddRule(helper, Is, "Coffee");

        // Act
        await CreateService(helper).DeleteTransactionCategoryAsync(helper.demoUser.Id, parent.ID);

        // Assert
        helper.UserDataContext.AutomaticRules.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteTransactionCategoryIntoParentAsync_WhenExcludedByCondition_ShouldExcludeParent()
    {
        // Arrange
        var helper = new TestHelper();
        var parent = AddCategory(helper, "Drinks");
        var child = AddCategory(helper, "Coffee", parent.Value);
        var rule = AddRule(helper, IsNot, "Coffee");

        // Act
        await CreateService(helper)
            .DeleteTransactionCategoryIntoParentAsync(helper.demoUser.Id, child.ID);

        // Assert
        helper.UserDataContext.AutomaticRules.Should().Equal(rule);
        rule.Conditions.Should().ContainSingle().Which.Value.Should().Be(parent.Value);
    }

    // The parent holds more than the merged category did, so "is" parent would match more.
    [Fact]
    public async Task DeleteTransactionCategoryIntoParentAsync_WhenRequiredByCondition_ShouldRemoveRule()
    {
        // Arrange
        var helper = new TestHelper();
        var parent = AddCategory(helper, "Drinks");
        var child = AddCategory(helper, "Coffee", parent.Value);
        AddRule(helper, Is, "Coffee");

        // Act
        await CreateService(helper)
            .DeleteTransactionCategoryIntoParentAsync(helper.demoUser.Id, child.ID);

        // Assert
        helper.UserDataContext.AutomaticRules.Should().BeEmpty();
    }

    [Theory]
    [InlineData(Is)]
    [InlineData(IsNot)]
    public async Task DeleteTransactionCategoryIntoParentAsync_WhenTopLevelUsedInCondition_ShouldRemoveRule(
        string conditionOperator
    )
    {
        // Arrange
        var helper = new TestHelper();
        var category = AddCategory(helper, "Coffee");
        AddRule(helper, conditionOperator, "Coffee");

        // Act
        await CreateService(helper)
            .DeleteTransactionCategoryIntoParentAsync(helper.demoUser.Id, category.ID);

        // Assert
        helper.UserDataContext.AutomaticRules.Should().BeEmpty();
    }

    [Fact]
    public async Task ClearBuiltInTransactionCategoryReferencesAsync_WhenUsedInCondition_ShouldRemoveRule()
    {
        // Arrange
        var helper = new TestHelper();
        var builtInValues = TransactionCategoriesConstants
            .DefaultTransactionCategories.Select(c => c.Value)
            .ToList();
        // A category of the user's own with a built-in name stays after built-ins are turned off.
        var ownCategory = AddCategory(helper, builtInValues[0]);
        var ownCategoryRule = AddRule(helper, Is, ownCategory.Value);
        AddRule(helper, IsNot, builtInValues[1].ToUpperInvariant());

        // Act
        await CreateService(helper)
            .ClearBuiltInTransactionCategoryReferencesAsync(helper.demoUser.Id);
        await helper.UserDataContext.SaveChangesAsync();

        // Assert
        helper.UserDataContext.AutomaticRules.Should().Equal(ownCategoryRule);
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
