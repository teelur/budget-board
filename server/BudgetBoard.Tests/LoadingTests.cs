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

/// <summary>
/// Services load a user's transactions only for the operations that use them. Each test starts with
/// nothing tracked, as a new request would, so that earlier loads cannot hide a missing one.
/// </summary>
public class LoadingTests
{
    [Fact]
    public async Task TransactionCategoryService_LoadsTransactionsOnlyToChangeThem()
    {
        var (helper, account, transaction) = await SeedAsync();
        var category = new Category
        {
            Value = "Old",
            Parent = string.Empty,
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.TransactionCategories.Add(category);
        transaction.Category = "Old";
        await helper.UserDataContext.SaveChangesAsync();
        var service = new TransactionCategoryService(
            Mock.Of<ILogger<ITransactionCategoryService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        helper.UserDataContext.ChangeTracker.Clear();
        await service.ReadTransactionCategoriesAsync(helper.demoUser.Id);
        TrackedTransactions(helper).Should().BeEmpty();

        helper.UserDataContext.ChangeTracker.Clear();
        await service.UpdateTransactionCategoryAsync(
            helper.demoUser.Id,
            new TransactionCategoryUpdateRequest
            {
                ID = category.ID,
                Value = "New",
                Parent = string.Empty,
            }
        );
        helper.UserDataContext.Transactions.Single().Category.Should().Be("New");
    }

    [Fact]
    public async Task AutomaticRuleService_LoadsTransactionsOnlyToRunRules()
    {
        var (helper, _, transaction) = await SeedAsync();
        transaction.MerchantName = "Corner Shop";
        var rule = new AutomaticRuleFaker(helper.demoUser.Id).Generate();
        rule.Conditions =
        [
            new RuleCondition
            {
                RuleID = rule.ID,
                Field = AutomaticRuleConstants.TransactionFields.Merchant,
                Operator = AutomaticRuleConstants.ConditionalOperators.Contains,
                Value = "corner",
            },
        ];
        rule.Actions =
        [
            new RuleAction
            {
                RuleID = rule.ID,
                Field = AutomaticRuleConstants.TransactionFields.Merchant,
                Operator = AutomaticRuleConstants.ActionOperators.Set,
                Value = "Shop",
            },
        ];
        helper.UserDataContext.AutomaticRules.Add(rule);
        await helper.UserDataContext.SaveChangesAsync();
        var updated = new List<Guid>();
        var transactions = new Mock<ITransactionService>();
        transactions
            .Setup(t =>
                t.UpdateTransactionsAsync(
                    helper.demoUser.Id,
                    It.IsAny<IEnumerable<ITransactionUpdateRequest>>(),
                    It.IsAny<bool>()
                )
            )
            .Callback<Guid, IEnumerable<ITransactionUpdateRequest>, bool>(
                (_, requests, _) => updated.AddRange(requests.Select(r => r.ID))
            );
        var service = new AutomaticRuleService(
            Mock.Of<ILogger<IAutomaticRuleService>>(),
            helper.UserDataContext,
            transactions.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        helper.UserDataContext.ChangeTracker.Clear();
        await service.ReadAutomaticRulesAsync(helper.demoUser.Id);
        TrackedTransactions(helper).Should().BeEmpty();

        helper.UserDataContext.ChangeTracker.Clear();
        await service.RunSavedAutomaticRulesAsync(helper.demoUser.Id);
        updated.Should().Equal(transaction.ID);
    }

    [Fact]
    public async Task AccountService_LoadsTransactionsOnlyToChangeThem()
    {
        var (helper, account, transaction) = await SeedAsync();
        var changed = new List<Guid>();
        var transactions = new Mock<ITransactionService>();
        transactions
            .Setup(t =>
                t.DeleteTransactionsAsync(helper.demoUser.Id, It.IsAny<IEnumerable<Guid>>(), true)
            )
            .Callback<Guid, IEnumerable<Guid>, bool>((_, ids, _) => changed.AddRange(ids));
        var service = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            transactions.Object,
            new NowProvider(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        helper.UserDataContext.ChangeTracker.Clear();
        await service.DeleteAccountAsync(helper.demoUser.Id, account.ID, false);
        TrackedTransactions(helper).Should().BeEmpty();

        helper.UserDataContext.ChangeTracker.Clear();
        await service.DeleteAccountAsync(helper.demoUser.Id, account.ID, true);
        changed.Should().Equal(transaction.ID);
    }

    [Fact]
    public async Task RecurringRuleService_LoadsOnlyTheTransactionsBeingChanged()
    {
        var (helper, account, transaction) = await SeedAsync();
        var linked = new TransactionFaker([account.ID]).Generate();
        var rule = new RecurringRule
        {
            UserID = helper.demoUser.Id,
            AccountID = account.ID,
            MerchantName = "Rent",
            Cadence = "monthly",
            StartDate = transaction.Date,
        };
        linked.RecurringRuleID = rule.ID;
        helper.UserDataContext.Transactions.Add(linked);
        helper.UserDataContext.RecurringRules.Add(rule);
        await helper.UserDataContext.SaveChangesAsync();
        var service = new RecurringRuleService(
            Mock.Of<ILogger<IRecurringRuleService>>(),
            helper.UserDataContext,
            new NowProvider(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        helper.UserDataContext.ChangeTracker.Clear();
        await service.UpdateRecurringRuleAsync(
            helper.demoUser.Id,
            new RecurringRuleUpdateRequest
            {
                ID = rule.ID,
                AccountID = account.ID,
                MerchantName = "Mortgage",
                Cadence = new RecurringCadence
                {
                    Version = 1,
                    Unit = "Month",
                    Interval = 1,
                },
                StartDate = transaction.Date,
                AmountMode = "Fixed",
                Amount = -100,
            }
        );
        TrackedTransactions(helper).Should().BeEmpty();

        helper.UserDataContext.ChangeTracker.Clear();
        await service.ExcludeTransactionsAsync(helper.demoUser.Id, rule.ID, [transaction.ID]);

        TrackedTransactions(helper).Should().Equal(transaction.ID);
        helper.UserDataContext.RecurringRuleExclusions.Should().ContainSingle();
    }

    private static IEnumerable<Guid> TrackedTransactions(TestHelper helper) =>
        helper.UserDataContext.ChangeTracker.Entries<Transaction>().Select(e => e.Entity.ID);

    private static async Task<(TestHelper, Account, Transaction)> SeedAsync()
    {
        var helper = new TestHelper();
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        account.Deleted = null;
        var institution = new Institution { Name = "Bank", UserID = helper.demoUser.Id };
        account.InstitutionID = institution.ID;
        helper.UserDataContext.Institutions.Add(institution);
        var transaction = new TransactionFaker([account.ID]).Generate();
        transaction.Deleted = null;
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.Add(transaction);
        await helper.UserDataContext.SaveChangesAsync();
        return (helper, account, transaction);
    }
}
