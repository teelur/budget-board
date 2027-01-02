using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

/// <summary>
/// Deleting and restoring through the real account, institution and transaction services.
/// </summary>
public class SoftDeleteTests
{
    [Fact]
    public async Task DeleteAccountAsync_WhenATransactionWasAlreadyDeleted_LeavesTheBalanceAlone()
    {
        var fixture = await Fixture.CreateAsync();
        await fixture.Transactions.DeleteTransactionsAsync(fixture.UserId, [fixture.Expense.ID]);

        await fixture.Accounts.DeleteAccountAsync(fixture.UserId, fixture.First.ID, true);

        fixture.Balance.Should().Be(110);
    }

    [Fact]
    public async Task DeleteTransactionsAndRestoreTransactionsAsync_WhenRepeated_ChangeNothing()
    {
        var fixture = await Fixture.CreateAsync();
        Guid[] ids = [fixture.Expense.ID];

        await fixture.Transactions.RestoreTransactionsAsync(fixture.UserId, ids);
        fixture.Balance.Should().Be(100);

        await fixture.Transactions.DeleteTransactionsAsync(fixture.UserId, ids);
        await fixture.Transactions.DeleteTransactionsAsync(fixture.UserId, ids);
        fixture.Balance.Should().Be(110);

        await fixture.Transactions.RestoreTransactionsAsync(fixture.UserId, ids);
        await fixture.Transactions.RestoreTransactionsAsync(fixture.UserId, ids);
        fixture.Balance.Should().Be(100);
    }

    [Fact]
    public async Task DeleteAccountAsync_ForTheLastAccountOfABank_KeepsOtherAccountsTransactions()
    {
        var fixture = await Fixture.CreateAsync();
        await fixture.Accounts.DeleteAccountAsync(fixture.UserId, fixture.First.ID, false);

        await fixture.Accounts.DeleteAccountAsync(fixture.UserId, fixture.Second.ID, true);

        fixture.Institution.Deleted.Should().NotBeNull();
        fixture.Expense.Deleted.Should().BeNull();
        fixture.Balance.Should().Be(100);
    }

    /// <summary>
    /// One bank with two manual accounts. The first has an expense of 10 and a balance of 100.
    /// </summary>
    private sealed class Fixture
    {
        private readonly TestHelper _helper = new();

        public Guid UserId => _helper.demoUser.Id;
        public Institution Institution { get; private set; } = null!;
        public Account First { get; private set; } = null!;
        public Account Second { get; private set; } = null!;
        public Transaction Expense { get; private set; } = null!;
        public TransactionService Transactions { get; private set; } = null!;
        public AccountService Accounts { get; private set; } = null!;

        public decimal Balance =>
            _helper
                .UserDataContext.Balances.Where(b => b.AccountID == First.ID)
                .OrderByDescending(b => b.Date)
                .First()
                .Amount;

        public static async Task<Fixture> CreateAsync()
        {
            var fixture = new Fixture();
            await fixture.SeedAsync();
            return fixture;
        }

        private async Task SeedAsync()
        {
            var context = _helper.UserDataContext;
            var now = new NowProvider();
            var responses = TestHelper.CreateMockLocalizer<ResponseStrings>();
            var logs = TestHelper.CreateMockLocalizer<LogStrings>();
            Transactions = new TransactionService(
                Mock.Of<ILogger<ITransactionService>>(),
                context,
                now,
                Mock.Of<IAutomaticTransactionCategorizerService>(),
                responses,
                logs,
                new TagService(context, responses),
                Mock.Of<IRecurringRuleService>(),
                TestHelper.CreateMockNotificationActivityService()
            );
            Accounts = new AccountService(
                Mock.Of<ILogger<IAccountService>>(),
                context,
                new InstitutionService(
                    Mock.Of<ILogger<IInstitutionService>>(),
                    context,
                    now,
                    responses,
                    logs
                ),
                Transactions,
                now,
                responses,
                logs
            );

            Institution = new Institution { Name = "Bank", UserID = UserId };
            First = ManualAccount();
            Second = ManualAccount();
            Expense = new TransactionFaker([First.ID]).Generate();
            Expense.Amount = -10;
            Expense.Deleted = null;

            context.Institutions.Add(Institution);
            context.Accounts.AddRange(First, Second);
            context.Transactions.Add(Expense);
            context.Balances.Add(
                new Balance
                {
                    AccountID = First.ID,
                    Date = Expense.Date,
                    Amount = 100,
                }
            );
            await context.SaveChangesAsync();
        }

        private Account ManualAccount()
        {
            var account = new AccountFaker(UserId).Generate();
            account.Source = AccountSource.Manual;
            account.InstitutionID = Institution.ID;
            account.Deleted = null;
            return account;
        }
    }
}
