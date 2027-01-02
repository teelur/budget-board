using System.Data.Common;
using Bogus;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using Npgsql;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class AccountServiceTests()
{
    private readonly Faker<AccountUpdateRequest> _accountUpdateRequestFaker =
        new Faker<AccountUpdateRequest>()
            .RuleFor(a => a.Name, f => f.Finance.AccountName())
            .RuleFor(a => a.Type, f => f.Finance.TransactionType())
            .RuleFor(a => a.HideTransactions, f => true)
            .RuleFor(a => a.HideAccount, f => true)
            .RuleFor(a => a.InterestRate, f => f.Finance.Amount(0, 0.25M))
            .RuleFor(a => a.Source, f => f.PickRandom<string>(EnumText<AccountSource>.All));

    #region CreateAccountAsync
    [Fact]
    public async Task CreateAccountAsync_WhenRequestIsValid_ShouldCreateAccount()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var institutionFaker = new InstitutionFaker(helper.demoUser.Id);
        var institution = institutionFaker.Generate();

        helper.UserDataContext.Institutions.Add(institution);
        helper.UserDataContext.SaveChanges();

        var account = new AccountCreateRequest
        {
            Name = "My Account",
            InstitutionID = institution.ID,
        };

        // Act
        await accountService.CreateAccountAsync(helper.demoUser.Id, account);

        // Assert
        helper.demoUser.Accounts.Should().HaveCount(1);
        helper.demoUser.Accounts.Single().Name.Should().Be(account.Name);
        helper.demoUser.Accounts.Single().InstitutionID.Should().Be(account.InstitutionID);
        helper.demoUser.Accounts.Single().Source.Should().Be(AccountSource.Manual);
        helper.demoUser.Accounts.Single().UserID.Should().Be(helper.demoUser.Id);
    }

    [Fact]
    public async Task CreateAccountAsync_InvalidInstitutionId_ThrowsError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var account = new AccountCreateRequest
        {
            Name = "My Account",
            InstitutionID = Guid.NewGuid(),
        };

        // Act
        var createAccountAct = () => accountService.CreateAccountAsync(helper.demoUser.Id, account);

        // Assert
        await createAccountAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidInstitutionIDError");
    }

    [Fact]
    public async Task CreateAccountAsync_WhenInstitutionDeleted_ShouldRestoreInstitution()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var institutionFaker = new InstitutionFaker(helper.demoUser.Id);
        var institution = institutionFaker.Generate();
        institution.Deleted = new Faker().Date.Past().ToUniversalTime();

        helper.UserDataContext.Institutions.Add(institution);
        helper.UserDataContext.SaveChanges();

        var account = new AccountCreateRequest
        {
            Name = "My Account",
            InstitutionID = institution.ID,
        };

        // Act
        await accountService.CreateAccountAsync(helper.demoUser.Id, account);

        // Assert
        helper.demoUser.Accounts.Should().HaveCount(1);
        helper.demoUser.Institutions.Single(i => i.ID == institution.ID).Deleted.Should().BeNull();
    }
    #endregion

    #region ReadAccountsAsync
    [Fact]
    public async Task ReadAccountsAsync_WhenAccounts_ShouldReturnOrderedAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        var today = new DateOnly(2026, 11, 30);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(np => np.Today).Returns(today);
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var firstAccount = accountFaker.Generate();
        firstAccount.Index = 0;

        var secondAccount = accountFaker.Generate();
        secondAccount.Index = 1;

        helper.UserDataContext.Accounts.AddRange(secondAccount, firstAccount);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await accountService.ReadAccountsAsync(helper.demoUser.Id);

        // Assert
        result.Should().HaveCount(2);
        result[0].Should().BeEquivalentTo(new AccountResponse(firstAccount, today));
        result[1].Should().BeEquivalentTo(new AccountResponse(secondAccount, today));
    }

    [Fact]
    public async Task ReadAccountsAsync_WhenFutureBalanceIsLatest_ShouldUseLatestBalanceThroughToday()
    {
        // Arrange
        var helper = new TestHelper();
        var today = new DateOnly(2026, 11, 30);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(np => np.Today).Returns(today);
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        account.Balances =
        [
            new Balance
            {
                AccountID = account.ID,
                Date = today.AddDays(-1),
                Amount = 100,
            },
            new Balance
            {
                AccountID = account.ID,
                Date = today,
                Amount = 150,
            },
            new Balance
            {
                AccountID = account.ID,
                Date = today.AddDays(1),
                Amount = 500,
            },
        ];

        var futureOnlyAccount = new AccountFaker(helper.demoUser.Id).Generate();
        futureOnlyAccount.Balances =
        [
            new Balance
            {
                AccountID = futureOnlyAccount.ID,
                Date = today.AddDays(1),
                Amount = 700,
            },
        ];

        helper.UserDataContext.Accounts.AddRange(account, futureOnlyAccount);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await accountService.ReadAccountsAsync(helper.demoUser.Id);

        // Assert
        var response = result.Single(a => a.ID == account.ID);
        response.CurrentBalance.Should().Be(150);
        response.BalanceDate.Should().Be(today);
        helper
            .UserDataContext.Balances.Single(b =>
                b.AccountID == account.ID && b.Date == today.AddDays(1)
            )
            .Amount.Should()
            .Be(500);

        var futureOnlyResponse = result.Single(a => a.ID == futureOnlyAccount.ID);
        futureOnlyResponse.CurrentBalance.Should().Be(0);
        futureOnlyResponse.BalanceDate.Should().BeNull();
    }
    #endregion

    #region UpdateAccountAsync
    [Fact]
    public async Task UpdateAccountAsync_ExistingAccount_ShouldUpdateAccount()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var editedAccount = _accountUpdateRequestFaker.Generate();
        editedAccount.ID = account.ID;

        // Act
        await accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        var updatedAccount = helper.UserDataContext.Accounts.Single(a => a.ID == account.ID);
        updatedAccount.Name.Should().Be(editedAccount.Name.Value);
        updatedAccount.Type.Should().Be(editedAccount.Type.Value);
        updatedAccount.HideTransactions.Should().Be(editedAccount.HideTransactions.Value);
        updatedAccount.HideAccount.Should().Be(editedAccount.HideAccount.Value);
        updatedAccount.InterestRate.Should().Be(editedAccount.InterestRate.Value);
        EnumText<AccountSource>.From(updatedAccount.Source).Should().Be(editedAccount.Source.Value);
    }

    [Fact]
    public async Task UpdateAccountAsync_InvalidAccount_ThrowsAccountNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var editedAccount = _accountUpdateRequestFaker.Generate();
        editedAccount.ID = Guid.NewGuid();

        // Act
        var updateAccountAct = () =>
            accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        await updateAccountAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AccountNotFoundError");
    }

    [Fact]
    public async Task UpdateAccountAsync_WhenPropertyIsOmitted_DoesNotUpdateAccount()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var originalAccount = new Account
        {
            ID = account.ID,
            Name = account.Name,
            Type = account.Type,
            HideTransactions = account.HideTransactions,
            HideAccount = account.HideAccount,
            InterestRate = account.InterestRate,
            Source = account.Source,
            Index = account.Index,
            Deleted = account.Deleted,
            InstitutionID = account.InstitutionID,
            UserID = account.UserID,
        };

        var editedAccount = new AccountUpdateRequest
        {
            ID = account.ID,
            Name = "test",
            HideAccount = true,
        };

        // Act
        await accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        var updatedAccount = helper.UserDataContext.Accounts.Single(a => a.ID == account.ID);
        updatedAccount.Name.Should().Be("test");
        updatedAccount.HideAccount.Should().BeTrue();
        updatedAccount.Type.Should().Be(originalAccount.Type);
        updatedAccount.HideTransactions.Should().Be(originalAccount.HideTransactions);
        updatedAccount.InterestRate.Should().Be(originalAccount.InterestRate);
    }

    [Fact]
    public async Task UpdateAccountAsync_WhenInvalidSource_ShouldThrowError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var editedAccount = new AccountUpdateRequest { ID = account.ID, Source = "InvalidSource" };

        // Act
        var updateAccountAct = () =>
            accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        await updateAccountAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidAccountSourceError");
    }

    [Fact]
    public async Task UpdateAccountAsync_WhenNameIsWhitespace_ShouldNotUpdateName()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        var originalHideAccount = account.HideAccount;

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var editedAccount = new AccountUpdateRequest
        {
            ID = account.ID,
            Name = "   ",
            HideAccount = !originalHideAccount,
        };

        // Act
        await accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        var updatedAccount = helper.UserDataContext.Accounts.Single(a => a.ID == account.ID);
        updatedAccount.Name.Should().Be(account.Name);
        updatedAccount.HideAccount.Should().Be(!originalHideAccount);
    }

    [Fact]
    public async Task UpdateAccountAsync_WhenTypeIsNull_ShouldSetTypeToEmptyString()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var editedAccount = new AccountUpdateRequest { ID = account.ID, Type = (string?)null };

        // Act
        await accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        var updatedAccount = helper.UserDataContext.Accounts.Single(a => a.ID == account.ID);
        updatedAccount.Type.Should().Be(string.Empty);
    }

    [Fact]
    public async Task UpdateAccountAsync_WhenSourceIsEmpty_ShouldThrowInvalidAccountSourceError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var editedAccount = new AccountUpdateRequest { ID = account.ID, Source = string.Empty };

        // Act
        var updateAccountAct = () =>
            accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        await updateAccountAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidAccountSourceError");
    }

    [Fact]
    public async Task UpdateAccountAsync_WhenSourceIsNull_ShouldThrowInvalidAccountSourceError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var editedAccount = new AccountUpdateRequest { ID = account.ID, Source = (string?)null };

        // Act
        var updateAccountAct = () =>
            accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        await updateAccountAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidAccountSourceError");
    }

    [Fact]
    public async Task UpdateAccountAsync_WhenSourceIsWhitespace_ShouldThrowInvalidAccountSourceError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var editedAccount = new AccountUpdateRequest { ID = account.ID, Source = " " };

        // Act
        var updateAccountAct = () =>
            accountService.UpdateAccountAsync(helper.demoUser.Id, editedAccount);

        // Assert
        await updateAccountAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidAccountSourceError");
    }

    #endregion

    #region DeleteAccountAsync
    [Fact]
    public async Task DeleteAccountAsync_ExistingAccount_ShouldDeleteAccount()
    {
        // Arrange
        var fakeDate = new Faker().Date.Past().ToUniversalTime();

        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock.Setup(np => np.UtcNow).Returns(fakeDate);

        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.DeleteAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        var deletedAccount = helper.demoUser.Accounts.Single(a => a.ID == account.ID);
        deletedAccount.Deleted.Should().Be(fakeDate);
        deletedAccount.Source.Should().Be(AccountSource.Manual);
        deletedAccount.Type.Should().Be(string.Empty);
    }

    [Fact]
    public async Task DeleteAccountAsync_InvalidAccount_ThrowsAccountNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        // Act
        var deleteAccountAct = () =>
            accountService.DeleteAccountAsync(helper.demoUser.Id, Guid.NewGuid());

        // Assert
        await deleteAccountAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AccountNotFoundError");
    }

    [Fact]
    public async Task DeleteAccountAsync_WhenDeleteTransactionsIsTrue_ShouldDeleteTransactions()
    {
        // Arrange
        var fakeDate = new Faker().Date.Past().ToUniversalTime();

        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock.Setup(np => np.UtcNow).Returns(fakeDate);

        var transactionServiceMock = new Mock<ITransactionService>();

        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            transactionServiceMock.Object,
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        var transactionFaker = new TransactionFaker([account.ID]);
        var transaction = transactionFaker.Generate();
        transaction.AccountID = account.ID;

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.Add(transaction);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.DeleteAccountAsync(helper.demoUser.Id, account.ID, true);

        // Assert
        helper.demoUser.Accounts.Single(a => a.ID == account.ID).Deleted.Should().Be(fakeDate);
        var deletedTransaction = helper
            .demoUser.Accounts.Single(a => a.ID == account.ID)
            .Transactions.Single(t => t.ID == transaction.ID);
        transactionServiceMock.Verify(
            ts => ts.DeleteTransactionsAsync(helper.demoUser.Id, new[] { transaction.ID }, true),
            Times.Once
        );
    }

    [Fact]
    public async Task DeleteAccountAsync_DeleteLastAccount_ShouldDeleteInstitution()
    {
        // Arrange
        var fakeDate = new Faker().Date.Past().ToUniversalTime();

        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock.Setup(np => np.UtcNow).Returns(fakeDate);

        var institutionServiceMock = new Mock<IInstitutionService>();

        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            institutionServiceMock.Object,
            Mock.Of<ITransactionService>(),
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var institutionFaker = new InstitutionFaker(helper.demoUser.Id);
        var institution = institutionFaker.Generate();

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.InstitutionID = institution.ID;

        helper.UserDataContext.Institutions.Add(institution);
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.DeleteAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        institutionServiceMock.Verify(
            isvc => isvc.DeleteInstitutionAsync(helper.demoUser.Id, institution.ID, false, true),
            Times.Once
        );
    }

    [Fact]
    public async Task DeleteAccountAsync_DeleteNotLastAccount_ShouldNotDeleteInstitution()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var institutionFaker = new InstitutionFaker(helper.demoUser.Id);
        var institution = institutionFaker.Generate();

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.InstitutionID = institution.ID;

        var secondAccount = accountFaker.Generate();
        secondAccount.InstitutionID = institution.ID;

        helper.UserDataContext.Institutions.Add(institution);
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Accounts.Add(secondAccount);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.DeleteAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        helper.demoUser.Institutions.Single(i => i.ID == institution.ID).Deleted.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAccountAsync_WhenAllAccountsAreDeleted_ShouldDeleteInstitution()
    {
        // Arrange
        var helper = new TestHelper();
        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock.Setup(np => np.UtcNow).Returns(DateTime.UtcNow);
        var institutionService = new InstitutionService(
            Mock.Of<ILogger<IInstitutionService>>(),
            helper.UserDataContext,
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            institutionService,
            Mock.Of<ITransactionService>(),
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var institution = new InstitutionFaker(helper.demoUser.Id).Generate();
        var accounts = new AccountFaker(helper.demoUser.Id).Generate(2);
        accounts.ForEach(account => account.InstitutionID = institution.ID);

        helper.UserDataContext.Institutions.Add(institution);
        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.DeleteAccountAsync(helper.demoUser.Id, accounts[0].ID);
        await accountService.DeleteAccountAsync(helper.demoUser.Id, accounts[1].ID);

        // Assert
        helper
            .UserDataContext.Institutions.Single(i => i.ID == institution.ID)
            .Deleted.Should()
            .NotBeNull();
        helper
            .UserDataContext.Accounts.Where(a => a.InstitutionID == institution.ID)
            .Should()
            .OnlyContain(a => a.Deleted != null);
    }

    [Fact]
    public async Task DeleteAccountAsync_WithLinkedLunchFlowAccount_ShouldClearLink()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var lunchFlowAccount = lunchFlowAccountFaker.Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.DeleteAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        helper.demoUser.Accounts.Single(a => a.ID == account.ID).Deleted.Should().NotBeNull();
        helper
            .UserDataContext.LunchFlowAccounts.Single(a => a.ID == lunchFlowAccount.ID)
            .LinkedAccountId.Should()
            .BeNull();
        helper
            .UserDataContext.LunchFlowAccounts.Single(a => a.ID == lunchFlowAccount.ID)
            .LastSync.Should()
            .BeNull();
    }

    [Fact]
    public async Task DeleteAccountAsync_WithLinkedSimpleFinAccount_ShouldClearLink()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        var orgFaker = new SimpleFinOrganizationFaker(helper.demoUser.Id);
        var org = orgFaker.Generate();

        var simpleFinAccountFaker = new SimpleFinAccountFaker(helper.demoUser.Id, org.ID);
        var simpleFinAccount = simpleFinAccountFaker.Generate();
        simpleFinAccount.LinkedAccountId = account.ID;

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SimpleFinOrganizations.Add(org);
        helper.UserDataContext.SimpleFinAccounts.Add(simpleFinAccount);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.DeleteAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        helper.demoUser.Accounts.Single(a => a.ID == account.ID).Deleted.Should().NotBeNull();
        helper
            .UserDataContext.SimpleFinAccounts.Single(a => a.ID == simpleFinAccount.ID)
            .LinkedAccountId.Should()
            .BeNull();
        helper
            .UserDataContext.SimpleFinAccounts.Single(a => a.ID == simpleFinAccount.ID)
            .LastSync.Should()
            .BeNull();
    }
    #endregion

    #region RestoreAccountAsync
    [Fact]
    public async Task RestoreAccountAsync_ExistingAccount_ShouldRestoreAccount()
    {
        // Arrange
        var fakeDate = new Faker().Date.Past().ToUniversalTime();

        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock.Setup(np => np.UtcNow).Returns(fakeDate);

        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Deleted = fakeDate;

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.RestoreAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        helper.demoUser.Accounts.Single(a => a.ID == account.ID).Deleted.Should().BeNull();
    }

    [Fact]
    public async Task RestoreAccountAsync_InvalidAccount_ThrowsAccountNotFoundError()
    {
        // Arrange
        var fakeDate = new Faker().Date.Past().ToUniversalTime();

        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock.Setup(np => np.UtcNow).Returns(fakeDate);

        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Deleted = fakeDate;

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        var invalidGuid = Guid.NewGuid();

        // Act
        var restoreAccountAct = () =>
            accountService.RestoreAccountAsync(helper.demoUser.Id, invalidGuid);

        // Assert
        await restoreAccountAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AccountNotFoundError");
    }

    [Fact]
    public async Task RestoreAccountAsync_WhenRestoreTransactionsIsTrue_ShouldRestoreTransactions()
    {
        // Arrange
        var fakeDate = new Faker().Date.Past().ToUniversalTime();

        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock.Setup(np => np.UtcNow).Returns(fakeDate);

        var transactionServiceMock = new Mock<ITransactionService>();

        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            transactionServiceMock.Object,
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Deleted = fakeDate;

        var transactionFaker = new TransactionFaker([account.ID]);
        var transaction = transactionFaker.Generate();

        transaction.Deleted = fakeDate;

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.Add(transaction);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.RestoreAccountAsync(helper.demoUser.Id, account.ID, true);

        // Assert
        helper.demoUser.Accounts.Single(a => a.ID == account.ID).Deleted.Should().BeNull();
        transactionServiceMock.Verify(
            ts => ts.RestoreTransactionsAsync(helper.demoUser.Id, new[] { transaction.ID }, true),
            Times.Once
        );
    }

    [Fact]
    public async Task RestoreAccountAsync_RestoreAccount_ShouldRestoreInstitution()
    {
        // Arrange
        var fakeDate = new Faker().Date.Past().ToUniversalTime();

        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock.Setup(np => np.UtcNow).Returns(fakeDate);

        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            nowProviderMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var institutionFaker = new InstitutionFaker(helper.demoUser.Id);
        var institution = institutionFaker.Generate();
        institution.Deleted = fakeDate;

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.InstitutionID = institution.ID;

        helper.UserDataContext.Institutions.Add(institution);
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.RestoreAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        helper.demoUser.Institutions.Single(i => i.ID == institution.ID).Deleted.Should().BeNull();
    }
    #endregion

    #region OrderAccountsAsync
    [Fact]
    public async Task OrderAccountsAsync_WhenExistingAccounts_ShouldOrderAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(10);
        var rnd = new Random();
        accounts = [.. accounts.OrderBy(a => rnd.Next())];
        for (int i = 0; i < accounts.Count; i++)
        {
            accounts[i].Index = i;
        }

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        var orderedAccounts = new List<IAccountIndexRequest>();
        List<Account> shuffledAccounts = [.. accounts.OrderBy(a => Guid.NewGuid())];
        foreach (var account in shuffledAccounts)
        {
            orderedAccounts.Add(
                new AccountIndexRequest { ID = account.ID, Index = accounts.IndexOf(account) }
            );
        }

        // Act
        await accountService.OrderAccountsAsync(helper.demoUser.Id, orderedAccounts);

        // Assert
        helper
            .demoUser.Accounts.OrderBy(a => a.Index)
            .Select(a => a.ID)
            .Should()
            .BeEquivalentTo(orderedAccounts.OrderBy(o => o.Index).Select(o => o.ID));
    }

    [Fact]
    public async Task OrderAccountsAsync_InvalidAccount_ThrowsAccountNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(10);

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        List<IAccountIndexRequest> orderedAccounts = [];
        foreach (var account in accounts)
        {
            orderedAccounts.Add(
                new AccountIndexRequest { ID = account.ID, Index = accounts.IndexOf(account) }
            );
        }

        var invalidGuid = Guid.NewGuid();
        orderedAccounts.Add(new AccountIndexRequest { ID = invalidGuid, Index = accounts.Count });

        // Act
        var orderAccountsAct = () =>
            accountService.OrderAccountsAsync(helper.demoUser.Id, orderedAccounts);

        // Assert
        await orderAccountsAct
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AccountNotFoundError");
    }
    #endregion

    #region PermanentlyDeleteAccountAsync
    [Fact]
    public async Task PermanentlyDeleteAccountAsync_DeletedAccount_ShouldRemoveAccount()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Deleted = new Faker().Date.Past().ToUniversalTime();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.PermanentlyDeleteAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        helper.UserDataContext.Accounts.Should().NotContain(a => a.ID == account.ID);
    }

    [Fact]
    public async Task PermanentlyDeleteAccountAsync_WhenAllAccountsAreDeleted_ShouldRemoveInstitutionAfterLastAccount()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var institution = new InstitutionFaker(helper.demoUser.Id).Generate();
        var accounts = new AccountFaker(helper.demoUser.Id).Generate(2);
        accounts.ForEach(account =>
        {
            account.InstitutionID = institution.ID;
            account.Deleted = DateTime.UtcNow;
        });

        helper.UserDataContext.Institutions.Add(institution);
        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.PermanentlyDeleteAccountAsync(helper.demoUser.Id, accounts[0].ID);

        // Assert
        helper.UserDataContext.Institutions.Should().Contain(i => i.ID == institution.ID);
        helper.UserDataContext.Accounts.Should().Contain(a => a.ID == accounts[1].ID);

        // Act
        await accountService.PermanentlyDeleteAccountAsync(helper.demoUser.Id, accounts[1].ID);

        // Assert
        helper.UserDataContext.Institutions.Should().NotContain(i => i.ID == institution.ID);
        helper
            .UserDataContext.Accounts.Should()
            .NotContain(a => accounts.Any(account => account.ID == a.ID));
    }

    [SuperuserServiceTests.PostgreSqlFact]
    public async Task PermanentlyDeleteAccountAsync_ConcurrentDeletes_RemoveEmptyInstitution()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            "BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING"
        )!;
        var schema = $"account_delete_test_{Guid.NewGuid():N}";
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using (
            var createSchema = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", connection)
        )
        {
            await createSchema.ExecuteNonQueryAsync();
        }

        try
        {
            var scopedConnectionString = new NpgsqlConnectionStringBuilder(connectionString)
            {
                SearchPath = schema,
            }.ConnectionString;
            var lockAttempts = new InstitutionLockInterceptor();
            var options = new DbContextOptionsBuilder<UserDataContext>()
                .UseNpgsql(scopedConnectionString, options => options.EnableRetryOnFailure())
                .AddInterceptors(lockAttempts)
                .Options;
            await using var setup = new UserDataContext(options);
            await setup.Database.ExecuteSqlRawAsync(setup.Database.GenerateCreateScript());

            var user = new ApplicationUser { Id = Guid.NewGuid() };
            var institution = new Institution { UserID = user.Id, Name = "Bank" };
            var accounts = new[]
            {
                new Account
                {
                    UserID = user.Id,
                    InstitutionID = institution.ID,
                    Deleted = DateTime.UtcNow,
                },
                new Account
                {
                    UserID = user.Id,
                    InstitutionID = institution.ID,
                    Deleted = DateTime.UtcNow,
                },
            };
            setup.Users.Add(user);
            setup.Institutions.Add(institution);
            setup.Accounts.AddRange(accounts);
            await setup.SaveChangesAsync();

            var blockerOptions = new DbContextOptionsBuilder<UserDataContext>()
                .UseNpgsql(scopedConnectionString)
                .Options;
            await using var blocker = new UserDataContext(blockerOptions);
            await using var transaction = await blocker.Database.BeginTransactionAsync();
            await blocker.Database.ExecuteSqlAsync(
                $"""SELECT 1 FROM "Institution" WHERE "ID" = {institution.ID} FOR UPDATE"""
            );

            await using var firstContext = new UserDataContext(options);
            await using var secondContext = new UserDataContext(options);
            AccountService CreateService(UserDataContext context) =>
                new(
                    Mock.Of<ILogger<IAccountService>>(),
                    context,
                    Mock.Of<IInstitutionService>(),
                    Mock.Of<ITransactionService>(),
                    Mock.Of<INowProvider>(),
                    TestHelper.CreateMockLocalizer<ResponseStrings>(),
                    TestHelper.CreateMockLocalizer<LogStrings>()
                );

            var deletes = Task.WhenAll(
                CreateService(firstContext).PermanentlyDeleteAccountAsync(user.Id, accounts[0].ID),
                CreateService(secondContext).PermanentlyDeleteAccountAsync(user.Id, accounts[1].ID)
            );
            try
            {
                var firstCompleted = await Task.WhenAny(lockAttempts.BothStarted, deletes)
                    .WaitAsync(TimeSpan.FromSeconds(15));
                firstCompleted.Should().BeSameAs(lockAttempts.BothStarted);
                deletes.IsCompleted.Should().BeFalse();
            }
            finally
            {
                await transaction.RollbackAsync();
                await deletes.WaitAsync(TimeSpan.FromSeconds(15));
            }

            await using var verify = new UserDataContext(options);
            (await verify.Accounts.AnyAsync(a => a.InstitutionID == institution.ID))
                .Should()
                .BeFalse();
            (await verify.Institutions.AnyAsync(i => i.ID == institution.ID)).Should().BeFalse();
        }
        finally
        {
            await using var dropSchema = new NpgsqlCommand(
                $"DROP SCHEMA \"{schema}\" CASCADE",
                connection
            );
            await dropSchema.ExecuteNonQueryAsync();
        }
    }

    private sealed class InstitutionLockInterceptor : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _bothStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private int _attempts;

        public Task BothStarted => _bothStarted.Task;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains("FOR UPDATE OF i", StringComparison.Ordinal)
                && Interlocked.Increment(ref _attempts) == 2
            )
            {
                _bothStarted.TrySetResult();
            }
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task PermanentlyDeleteAccountAsync_InvalidAccount_ThrowsAccountNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        // Act
        var act = () =>
            accountService.PermanentlyDeleteAccountAsync(helper.demoUser.Id, Guid.NewGuid());

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AccountNotFoundError");
    }

    [Fact]
    public async Task PermanentlyDeleteAccountAsync_WithTransactionsAndBalances_ShouldRemoveAll()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Deleted = new Faker().Date.Past().ToUniversalTime();

        var transactionFaker = new TransactionFaker([account.ID]);
        var transactions = transactionFaker.Generate(3);

        var balanceFaker = new BalanceFaker([account.ID]);
        var balances = balanceFaker.Generate(3);

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.AddRange(transactions);
        helper.UserDataContext.Balances.AddRange(balances);
        helper.UserDataContext.SaveChanges();

        // Act
        await accountService.PermanentlyDeleteAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        helper.UserDataContext.Accounts.Should().NotContain(a => a.ID == account.ID);
        helper
            .UserDataContext.Transactions.Should()
            .NotContain(t => transactions.Select(tx => tx.ID).Contains(t.ID));
        helper
            .UserDataContext.Balances.Should()
            .NotContain(b => balances.Select(bl => bl.ID).Contains(b.ID));
    }

    [Fact]
    public async Task PermanentlyDeleteAccountAsync_WhenAccountNotDeleted_ShouldThrowError()
    {
        // Arrange
        var helper = new TestHelper();
        var accountService = new AccountService(
            Mock.Of<ILogger<IAccountService>>(),
            helper.UserDataContext,
            Mock.Of<IInstitutionService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();

        // Act
        var act = () =>
            accountService.PermanentlyDeleteAccountAsync(helper.demoUser.Id, account.ID);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AccountPermanentDeleteNotDeletedError");
    }
    #endregion
}
