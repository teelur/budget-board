using System.Globalization;
using System.Net;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Protected;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class LunchFlowServiceTests
{
    #region ConfigureApiKeyAsync
    [Fact]
    public async Task ConfigureApiKeyAsync_WhenCalledWithValidApiKey_ShouldUpdateApiKey()
    {
        // Arrange
        var helper = new TestHelper();

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(@"{""accounts"": [], ""total"": 0}"),
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowAccountServiceMock = new Mock<ILunchFlowAccountService>();
        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            lunchFlowAccountServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var validApiKey = "test-api-key-12345";

        // Act
        await lunchFlowService.ConfigureApiKeyAsync(helper.demoUser.Id, validApiKey);

        // Assert
        helper.UserDataContext.Users.Single().LunchFlowApiKey.Should().Be(validApiKey);
    }

    [Fact]
    public async Task ConfigureApiKeyAsync_WhenCalledWithEmptyApiKey_ShouldThrowException()
    {
        // Arrange
        var helper = new TestHelper();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var emptyApiKey = string.Empty;

        // Act & Assert
        await FluentActions
            .Invoking(async () =>
                await lunchFlowService.ConfigureApiKeyAsync(helper.demoUser.Id, emptyApiKey)
            )
            .Should()
            .ThrowAsync<BudgetBoardServiceException>();
    }

    [Fact]
    public async Task ConfigureApiKeyAsync_WhenCalledWithNullApiKey_ShouldThrowException()
    {
        // Arrange
        var helper = new TestHelper();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act & Assert
        await FluentActions
            .Invoking(async () =>
                await lunchFlowService.ConfigureApiKeyAsync(helper.demoUser.Id, null!)
            )
            .Should()
            .ThrowAsync<BudgetBoardServiceException>();
    }

    [Fact]
    public async Task ConfigureApiKeyAsync_WhenApiKeyFailsValidation_ShouldThrowException()
    {
        // Arrange
        var helper = new TestHelper();

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage { StatusCode = System.Net.HttpStatusCode.Unauthorized }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var invalidApiKey = "invalid-api-key";

        // Act & Assert
        await FluentActions
            .Invoking(async () =>
                await lunchFlowService.ConfigureApiKeyAsync(helper.demoUser.Id, invalidApiKey)
            )
            .Should()
            .ThrowAsync<BudgetBoardServiceException>();
    }

    [Fact]
    public async Task ConfigureApiKeyAsync_WhenCalledWithInvalidUserId_ShouldThrowException()
    {
        // Arrange
        var helper = new TestHelper();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var validApiKey = "test-api-key";
        var invalidUserId = Guid.NewGuid();

        // Act & Assert
        await FluentActions
            .Invoking(async () =>
                await lunchFlowService.ConfigureApiKeyAsync(invalidUserId, validApiKey)
            )
            .Should()
            .ThrowAsync<BudgetBoardServiceException>();
    }
    #endregion

    #region RemoveApiKeyAsync
    [Fact]
    public async Task RemoveApiKeyAsync_WhenCalled_ShouldRemoveApiKeyAndCleanupData()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "existing-api-key";

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Source = AccountSource.LunchFlow;
        helper.UserDataContext.Accounts.Add(account);

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var lunchFlowAccount = lunchFlowAccountFaker.Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var accountServiceMock = new Mock<IAccountService>();
        var lunchFlowAccountServiceMock = new Mock<ILunchFlowAccountService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            accountServiceMock.Object,
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            lunchFlowAccountServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        await lunchFlowService.RemoveApiKeyAsync(helper.demoUser.Id);

        // Assert
        helper.UserDataContext.Users.Single().LunchFlowApiKey.Should().BeEmpty();
        accountServiceMock.Verify(
            _ =>
                _.UpdateAccountAsync(
                    helper.demoUser.Id,
                    It.Is<IAccountUpdateRequest>(req =>
                        req.ID == account.ID
                        && req.Source.Value == EnumText<AccountSource>.From(AccountSource.Manual)
                    )
                ),
            Times.Once
        );
        lunchFlowAccountServiceMock.Verify(
            _ => _.DeleteLunchFlowAccountAsync(helper.demoUser.Id, lunchFlowAccount.ID),
            Times.Once
        );
    }

    [Fact]
    public async Task RemoveApiKeyAsync_WhenCalledWithInvalidUserId_ShouldThrowException()
    {
        // Arrange
        var helper = new TestHelper();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var invalidUserId = Guid.NewGuid();

        // Act & Assert
        await FluentActions
            .Invoking(async () => await lunchFlowService.RemoveApiKeyAsync(invalidUserId))
            .Should()
            .ThrowAsync<BudgetBoardServiceException>();
    }

    [Fact]
    public async Task RemoveApiKeyAsync_WhenAccountLinkedToLunchFlowAccount_ShouldUnlinkAndSetSourceToManual()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "existing-api-key";

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.Source = AccountSource.LunchFlow;
        helper.UserDataContext.Accounts.Add(account);

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var lunchFlowAccount = lunchFlowAccountFaker.Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var accountServiceMock = new Mock<IAccountService>();
        var lunchFlowAccountServiceMock = new Mock<ILunchFlowAccountService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            accountServiceMock.Object,
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            lunchFlowAccountServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        await lunchFlowService.RemoveApiKeyAsync(helper.demoUser.Id);

        // Assert
        helper.UserDataContext.Users.Single().LunchFlowApiKey.Should().BeEmpty();
        accountServiceMock.Verify(
            _ =>
                _.UpdateAccountAsync(
                    helper.demoUser.Id,
                    It.Is<IAccountUpdateRequest>(req =>
                        req.ID == account.ID
                        && req.Source.Value == EnumText<AccountSource>.From(AccountSource.Manual)
                    )
                ),
            Times.Once
        );
        lunchFlowAccountServiceMock.Verify(
            _ => _.DeleteLunchFlowAccountAsync(helper.demoUser.Id, lunchFlowAccount.ID),
            Times.Once
        );
    }

    [Fact]
    public async Task RemoveApiKeyAsync_WhenLinkedAccountIdIsNull_ShouldOnlyDeleteLunchFlowAccount()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "existing-api-key";

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        helper.UserDataContext.Accounts.Add(account);

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var lunchFlowAccount = lunchFlowAccountFaker.Generate();
        lunchFlowAccount.LinkedAccountId = null;
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var accountServiceMock = new Mock<IAccountService>();
        var lunchFlowAccountServiceMock = new Mock<ILunchFlowAccountService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            accountServiceMock.Object,
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            lunchFlowAccountServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        await lunchFlowService.RemoveApiKeyAsync(helper.demoUser.Id);

        // Assert
        helper.UserDataContext.Users.Single().LunchFlowApiKey.Should().BeEmpty();
        accountServiceMock.Verify(
            _ => _.UpdateAccountAsync(It.IsAny<Guid>(), It.IsAny<IAccountUpdateRequest>()),
            Times.Never
        );
        lunchFlowAccountServiceMock.Verify(
            _ => _.DeleteLunchFlowAccountAsync(helper.demoUser.Id, lunchFlowAccount.ID),
            Times.Once
        );
    }
    #endregion

    #region RefreshAccountsAsync
    [Fact]
    public async Task RefreshAccountsAsync_WhenCalledWithValidData_ShouldRefreshAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";
        await helper.UserDataContext.SaveChangesAsync();

        var jsonResponse =
            @"{
                ""accounts"": [
                    {
                        ""id"": ""12345"",
                        ""name"": ""Test Checking"",
                        ""institution_name"": ""Test Bank"",
                        ""institution_logo"": ""https://example.com/logo.png"",
                        ""provider"": ""test_provider"",
                        ""currency"": ""USD"",
                        ""status"": ""active""
                    }
                ],
                ""total"": 1
            }";

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1500.50,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/accounts")
                    && !req.RequestUri.ToString().Contains("/balance")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(jsonResponse),
                }
            );

        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/balance")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(balanceResponse),
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var nowProviderMock = Mock.Of<INowProvider>();
        Mock.Get(nowProviderMock).Setup(_ => _.UtcNow).Returns(DateTime.UtcNow);

        var lunchFlowAccountServiceMock = new Mock<ILunchFlowAccountService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            nowProviderMock,
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            lunchFlowAccountServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.RefreshAccountsAsync(helper.demoUser.Id);

        // Assert
        errors.Should().BeEmpty();
        lunchFlowAccountServiceMock.Verify(
            _ =>
                _.CreateLunchFlowAccountAsync(
                    helper.demoUser.Id,
                    It.Is<ILunchFlowAccountCreateRequest>(req =>
                        req.SyncID == "12345" && req.Name == "Test Checking"
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task RefreshAccountsAsync_WhenAccountExists_ShouldUpdateExistingAccount()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var existingAccount = lunchFlowAccountFaker.Generate();
        existingAccount.SyncID = "12345";
        existingAccount.Name = "Old Name";
        helper.UserDataContext.LunchFlowAccounts.Add(existingAccount);
        await helper.UserDataContext.SaveChangesAsync();

        var jsonResponse =
            @"{
                ""accounts"": [
                    {
                        ""id"": ""12345"",
                        ""name"": ""Updated Checking"",
                        ""institution_name"": ""Updated Bank"",
                        ""institution_logo"": ""https://example.com/logo.png"",
                        ""provider"": ""test_provider"",
                        ""currency"": ""USD"",
                        ""status"": ""active""
                    }
                ],
                ""total"": 1
            }";

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 2000.00,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/accounts")
                    && !req.RequestUri.ToString().Contains("/balance")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(jsonResponse),
                }
            );

        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/balance")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(balanceResponse),
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var nowProviderMock = Mock.Of<INowProvider>();
        Mock.Get(nowProviderMock).Setup(_ => _.UtcNow).Returns(DateTime.UtcNow);

        var lunchFlowAccountServiceMock = new Mock<ILunchFlowAccountService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            nowProviderMock,
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            lunchFlowAccountServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.RefreshAccountsAsync(helper.demoUser.Id);

        // Assert
        errors.Should().BeEmpty();
        lunchFlowAccountServiceMock.Verify(
            _ =>
                _.UpdateLunchFlowAccountAsync(
                    helper.demoUser.Id,
                    It.Is<ILunchFlowAccountUpdateRequest>(req =>
                        req.ID == existingAccount.ID && req.Name == "Updated Checking"
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task RefreshAccountsAsync_WhenApiKeyIsMissing_ShouldReturnErrors()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = string.Empty;
        await helper.UserDataContext.SaveChangesAsync();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.RefreshAccountsAsync(helper.demoUser.Id);

        // Assert
        errors.Should().NotBeEmpty();
        errors.Should().Contain(e => e.Contains("LunchFlow"));
    }

    [Fact]
    public async Task RefreshAccountsAsync_WhenInvalidJsonResponse_ShouldReturnErrors()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";
        await helper.UserDataContext.SaveChangesAsync();

        var invalidJsonResponse = "{ this is not valid json";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(invalidJsonResponse),
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.RefreshAccountsAsync(helper.demoUser.Id);

        // Assert
        errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task RefreshAccountsAsync_WhenBalanceRetrievalFails_ShouldReturnErrors()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";
        await helper.UserDataContext.SaveChangesAsync();

        var accountsResponse =
            @"{
                ""accounts"": [
                    {
                        ""id"": ""12345"",
                        ""name"": ""Test Checking"",
                        ""institution_name"": ""Test Bank"",
                        ""institution_logo"": ""https://example.com/logo.png"",
                        ""provider"": ""test_provider"",
                        ""currency"": ""USD"",
                        ""status"": ""active""
                    }
                ],
                ""total"": 1
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/accounts")
                    && !req.RequestUri.ToString().Contains("/balance")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(accountsResponse),
                }
            );

        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/balance")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.InternalServerError,
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.RefreshAccountsAsync(helper.demoUser.Id);

        // Assert
        errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task RefreshAccountsAsync_WhenOneAccountBalanceFails_ShouldContinueRefreshingRemainingAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";
        await helper.UserDataContext.SaveChangesAsync();

        var accountsResponse =
            @"{
                ""accounts"": [
                    {
                        ""id"": ""bad-account-id"",
                        ""name"": ""Broken Account"",
                        ""institution_name"": ""Test Bank"",
                        ""institution_logo"": ""https://example.com/logo.png"",
                        ""provider"": ""test_provider"",
                        ""currency"": ""USD"",
                        ""status"": ""active""
                    },
                    {
                        ""id"": ""good-account-id"",
                        ""name"": ""Healthy Account"",
                        ""institution_name"": ""Test Bank"",
                        ""institution_logo"": ""https://example.com/logo.png"",
                        ""provider"": ""test_provider"",
                        ""currency"": ""USD"",
                        ""status"": ""active""
                    }
                ],
                ""total"": 2
            }";

        var goodBalanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 2000.00,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                (HttpRequestMessage request, CancellationToken token) =>
                {
                    var url = request.RequestUri!.ToString();
                    if (url.Contains("/bad-account-id/balance"))
                    {
                        return new HttpResponseMessage
                        {
                            StatusCode = System.Net.HttpStatusCode.OK,
                            Content = new StringContent(@"{ ""balance"": null }"),
                        };
                    }

                    return new HttpResponseMessage
                    {
                        StatusCode = System.Net.HttpStatusCode.OK,
                        Content = new StringContent(
                            url.Contains("/balance") ? goodBalanceResponse : accountsResponse
                        ),
                    };
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowAccountServiceMock = new Mock<ILunchFlowAccountService>();
        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            lunchFlowAccountServiceMock.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.RefreshAccountsAsync(helper.demoUser.Id);

        // Assert
        errors.Should().ContainSingle(e => e.Contains("LunchFlowBalanceDataRetrievalError"));
        lunchFlowAccountServiceMock.Verify(
            _ =>
                _.CreateLunchFlowAccountAsync(
                    helper.demoUser.Id,
                    It.Is<ILunchFlowAccountCreateRequest>(req => req.SyncID == "good-account-id")
                ),
            Times.Once
        );
    }
    #endregion

    #region SyncTransactionHistoryAsync
    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenCalledWithValidData_ShouldSyncTransactionsAndBalances()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        helper.UserDataContext.Accounts.Add(account);

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var lunchFlowAccount = lunchFlowAccountFaker.Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        var transactionsResponse =
            @"{
                ""transactions"": [
                    {
                        ""id"": ""txn123"",
                        ""account_id"": ""12345"",
                        ""amount"": -50.25,
                        ""currency"": ""USD"",
                        ""date"": ""2024-01-15"",
                        ""merchant"": ""Test Store"",
                        ""description"": ""Purchase"",
                        ""is_pending"": false
                    }
                ],
                ""total"": 1
            }";

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1500.50,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/transactions")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(transactionsResponse),
                }
            );

        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/balance")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(balanceResponse),
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var nowProviderMock = Mock.Of<INowProvider>();
        Mock.Get(nowProviderMock).Setup(_ => _.UtcNow).Returns(DateTime.UtcNow);

        var transactionServiceMock = new Mock<ITransactionService>();
        var balanceServiceMock = new Mock<IBalanceService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            nowProviderMock,
            Mock.Of<IAccountService>(),
            transactionServiceMock.Object,
            balanceServiceMock.Object,
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().BeEmpty();
        transactionServiceMock.Verify(
            _ =>
                _.CreateTransactionAsync(
                    helper.demoUser,
                    It.Is<ITransactionCreateRequest>(req =>
                        req.SyncID == "txn123" && req.Amount == -50.25m
                    )
                ),
            Times.Once
        );
        balanceServiceMock.Verify(
            _ => _.CreateBalancesAsync(helper.demoUser.Id, It.IsAny<IBalanceCreateRequest>()),
            Times.AtMostOnce
        );
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenApiKeyIsMissing_ShouldReturnErrors()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = string.Empty;
        await helper.UserDataContext.SaveChangesAsync();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().NotBeEmpty();
        errors.Should().Contain(e => e.Contains("LunchFlow"));
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenAccountNotLinked_ShouldSkipSync()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var lunchFlowAccount = lunchFlowAccountFaker.Generate();
        lunchFlowAccount.LinkedAccountId = null;
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        using var httpClient = new HttpClient();
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var transactionServiceMock = new Mock<ITransactionService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            transactionServiceMock.Object,
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().BeEmpty();
        transactionServiceMock.Verify(
            _ => _.CreateTransactionAsync(It.IsAny<ApplicationUser>(), It.IsAny<ITransactionCreateRequest>()),
            Times.Never
        );
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenDuplicateTransaction_ShouldSkipDuplicate()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        helper.UserDataContext.Accounts.Add(account);

        var existingTransaction = new Transaction
        {
            ID = Guid.NewGuid(),
            SyncID = "txn123",
            AccountID = account.ID,
            Amount = -50.25m,
            Date = DateOnly.Parse("2024-01-15"),
            MerchantName = "Test Store",
            Source = TransactionSource.LunchFlow,
        };
        helper.UserDataContext.Transactions.Add(existingTransaction);

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var lunchFlowAccount = lunchFlowAccountFaker.Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        var transactionsResponse =
            @"{
                ""transactions"": [
                    {
                        ""id"": ""txn123"",
                        ""account_id"": ""12345"",
                        ""amount"": -50.25,
                        ""currency"": ""USD"",
                        ""date"": ""2024-01-15"",
                        ""merchant"": ""Test Store"",
                        ""description"": ""Purchase"",
                        ""is_pending"": false
                    }
                ],
                ""total"": 1
            }";

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1500.50,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/transactions")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(transactionsResponse),
                }
            );

        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req =>
                    req.RequestUri!.ToString().Contains("/balance")
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = System.Net.HttpStatusCode.OK,
                    Content = new StringContent(balanceResponse),
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var nowProviderMock = Mock.Of<INowProvider>();
        Mock.Get(nowProviderMock).Setup(_ => _.UtcNow).Returns(DateTime.UtcNow);

        var transactionServiceMock = new Mock<ITransactionService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            nowProviderMock,
            Mock.Of<IAccountService>(),
            transactionServiceMock.Object,
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().BeEmpty();
        transactionServiceMock.Verify(
            _ => _.CreateTransactionAsync(It.IsAny<ApplicationUser>(), It.IsAny<ITransactionCreateRequest>()),
            Times.Never
        );
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenExistingTransactionsDoNotMatch_ShouldCreateNewTransaction()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var unrelatedAccount = new AccountFaker(helper.demoUser.Id).Generate();
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.Accounts.AddRange(unrelatedAccount, account);

        helper.UserDataContext.Transactions.AddRange(
            new Transaction
            {
                ID = Guid.NewGuid(),
                SyncID = "existing-transaction",
                AccountID = account.ID,
                Amount = -10m,
                Date = DateOnly.Parse("2024-01-15"),
                MerchantName = "Existing Transaction",
                Source = TransactionSource.LunchFlow,
            },
            new Transaction
            {
                ID = Guid.NewGuid(),
                SyncID = null,
                AccountID = account.ID,
                Amount = -20m,
                Date = DateOnly.Parse("2024-01-14"),
                MerchantName = "Manual Transaction",
                Source = TransactionSource.Manual,
            }
        );

        var lunchFlowAccount = new LunchFlowAccountFaker(helper.demoUser.Id).Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        lunchFlowAccount.SyncID = "account-id";
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        var transactionsResponse =
            @"{
                ""transactions"": [
                    {
                        ""id"": ""new-transaction"",
                        ""account_id"": ""account-id"",
                        ""amount"": -30.00,
                        ""currency"": ""USD"",
                        ""date"": ""2024-01-16"",
                        ""merchant"": ""New Transaction"",
                        ""description"": ""Purchase"",
                        ""is_pending"": false
                    }
                ],
                ""total"": 1
            }";

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1500.50,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                (HttpRequestMessage request, CancellationToken token) =>
                    new HttpResponseMessage
                    {
                        StatusCode = System.Net.HttpStatusCode.OK,
                        Content = new StringContent(
                            request.RequestUri!.ToString().Contains("/transactions")
                                ? transactionsResponse
                                : balanceResponse
                        ),
                    }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var transactionServiceMock = new Mock<ITransactionService>();
        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            transactionServiceMock.Object,
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().BeEmpty();
        transactionServiceMock.Verify(
            _ =>
                _.CreateTransactionAsync(
                    helper.demoUser,
                    It.Is<ITransactionCreateRequest>(req => req.SyncID == "new-transaction")
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    // The Thai calendar reads the year of an ISO date differently, so this case needs the fix.
    [InlineData("th-TH")]
    public async Task SyncTransactionHistoryAsync_WhenSyncStartDateIsSet_ShouldSkipTransactionsBeforeStartDate(
        string culture
    )
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.Accounts.Add(account);

        var lunchFlowAccount = new LunchFlowAccountFaker(helper.demoUser.Id).Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        lunchFlowAccount.SyncStartDate = DateOnly.Parse("2024-01-15");
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        var transactionsResponse =
            @"{
                ""transactions"": [
                    {
                        ""id"": ""txn-before-start"",
                        ""account_id"": ""account-id"",
                        ""amount"": -10.00,
                        ""currency"": ""USD"",
                        ""date"": ""2024-01-14"",
                        ""merchant"": ""Before Start"",
                        ""description"": ""Ignored"",
                        ""is_pending"": false
                    },
                    {
                        ""id"": ""txn-on-start"",
                        ""account_id"": ""account-id"",
                        ""amount"": -25.00,
                        ""currency"": ""USD"",
                        ""date"": ""2024-01-15"",
                        ""merchant"": ""On Start"",
                        ""description"": ""Included"",
                        ""is_pending"": false
                    },
                    {
                        ""id"": ""txn-on-start"",
                        ""account_id"": ""account-id"",
                        ""amount"": -25.00,
                        ""currency"": ""USD"",
                        ""date"": ""2024-01-15"",
                        ""merchant"": ""On Start"",
                        ""description"": ""Included"",
                        ""is_pending"": false
                    }
                ],
                ""total"": 2
            }";

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1500.50,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                (HttpRequestMessage request, CancellationToken token) =>
                    new HttpResponseMessage
                    {
                        StatusCode = System.Net.HttpStatusCode.OK,
                        Content = new StringContent(
                            request.RequestUri!.ToString().Contains("/transactions")
                                ? transactionsResponse
                                : balanceResponse
                        ),
                    }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var transactionServiceMock = new Mock<ITransactionService>();
        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            transactionServiceMock.Object,
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        CultureInfo.CurrentCulture = new CultureInfo(culture);

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().BeEmpty();
        transactionServiceMock.Verify(
            _ =>
                _.CreateTransactionAsync(
                    helper.demoUser,
                    It.Is<ITransactionCreateRequest>(req =>
                        req.SyncID == "txn-on-start" && req.Date == new DateOnly(2024, 1, 15)
                    )
                ),
            Times.Once
        );
        transactionServiceMock.Verify(
            _ =>
                _.CreateTransactionAsync(
                    helper.demoUser,
                    It.Is<ITransactionCreateRequest>(req => req.SyncID == "txn-before-start")
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenTransactionPayloadIsInvalid_ShouldReturnRetrievalError()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.Accounts.Add(account);

        var lunchFlowAccount = new LunchFlowAccountFaker(helper.demoUser.Id).Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1500.50,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                (HttpRequestMessage request, CancellationToken token) =>
                    new HttpResponseMessage
                    {
                        StatusCode = System.Net.HttpStatusCode.OK,
                        Content = new StringContent(
                            request.RequestUri!.ToString().Contains("/transactions")
                                ? "{ this is not valid json"
                                : balanceResponse
                        ),
                    }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var transactionServiceMock = new Mock<ITransactionService>();
        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            transactionServiceMock.Object,
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().ContainSingle(e => e.Contains("LunchFlowTransactionDataRetrievalError"));
        transactionServiceMock.Verify(
            _ => _.CreateTransactionAsync(It.IsAny<ApplicationUser>(), It.IsAny<ITransactionCreateRequest>()),
            Times.Never
        );
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenLinkedAccountNotFound_ShouldReturnErrors()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var unrelatedAccount = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.Accounts.Add(unrelatedAccount);

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);
        var lunchFlowAccount = lunchFlowAccountFaker.Generate();
        lunchFlowAccount.LinkedAccountId = Guid.NewGuid(); // Non-existent account
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        var transactionsResponse =
            @"{
                ""transactions"": [
                    {
                        ""id"": ""txn123"",
                        ""account_id"": ""12345"",
                        ""amount"": -50.25,
                        ""currency"": ""USD"",
                        ""date"": ""2024-01-15"",
                        ""merchant"": ""Test Store"",
                        ""description"": ""Purchase"",
                        ""is_pending"": false
                    }
                ],
                ""total"": 1
            }";

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1500.50,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                (HttpRequestMessage request, CancellationToken token) =>
                {
                    return request.RequestUri!.ToString().Contains("/transactions")
                        ? new HttpResponseMessage
                        {
                            StatusCode = System.Net.HttpStatusCode.OK,
                            Content = new StringContent(transactionsResponse),
                        }
                        : new HttpResponseMessage
                        {
                            StatusCode = System.Net.HttpStatusCode.OK,
                            Content = new StringContent(balanceResponse),
                        };
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var nowProviderMock = Mock.Of<INowProvider>();
        Mock.Get(nowProviderMock).Setup(_ => _.UtcNow).Returns(DateTime.UtcNow);

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            nowProviderMock,
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().NotBeEmpty();
        errors.Should().Contain(e => e.Contains("AccountNotFoundError"));
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenBalancePayloadIsMissing_ShouldReturnRetrievalErrors()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var accountOne = new AccountFaker(helper.demoUser.Id).Generate();
        var accountTwo = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.Accounts.AddRange(accountOne, accountTwo);

        var lunchFlowAccountOne = new LunchFlowAccountFaker(helper.demoUser.Id).Generate();
        lunchFlowAccountOne.LinkedAccountId = accountOne.ID;
        lunchFlowAccountOne.SyncID = "invalid-balance";
        var lunchFlowAccountTwo = new LunchFlowAccountFaker(helper.demoUser.Id).Generate();
        lunchFlowAccountTwo.LinkedAccountId = accountTwo.ID;
        lunchFlowAccountTwo.SyncID = "null-balance";
        helper.UserDataContext.LunchFlowAccounts.AddRange(lunchFlowAccountOne, lunchFlowAccountTwo);

        await helper.UserDataContext.SaveChangesAsync();

        var transactionsResponse = @"{ ""transactions"": [], ""total"": 0 }";
        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                (HttpRequestMessage request, CancellationToken token) =>
                {
                    var url = request.RequestUri!.ToString();
                    if (url.Contains("/transactions"))
                    {
                        return new HttpResponseMessage
                        {
                            StatusCode = System.Net.HttpStatusCode.OK,
                            Content = new StringContent(transactionsResponse),
                        };
                    }

                    return new HttpResponseMessage
                    {
                        StatusCode = System.Net.HttpStatusCode.OK,
                        Content = new StringContent(
                            url.Contains("/invalid-balance/balance")
                                ? "{ this is not valid json"
                                : @"{ ""balance"": null }"
                        ),
                    };
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var balanceServiceMock = new Mock<IBalanceService>();
        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            balanceServiceMock.Object,
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().HaveCount(2);
        errors.Should().OnlyContain(e => e.Contains("LunchFlowBalanceDataRetrievalError"));
        balanceServiceMock.Verify(
            _ => _.CreateBalancesAsync(It.IsAny<Guid>(), It.IsAny<IBalanceCreateRequest>()),
            Times.Never
        );
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenBalanceServiceThrows_ShouldReturnSyncError()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.Accounts.Add(account);

        var lunchFlowAccount = new LunchFlowAccountFaker(helper.demoUser.Id).Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        lunchFlowAccount.SyncID = "throws-balance";
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);

        await helper.UserDataContext.SaveChangesAsync();

        var transactionsResponse = @"{ ""transactions"": [], ""total"": 0 }";
        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1500.50,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                (HttpRequestMessage request, CancellationToken token) =>
                    new HttpResponseMessage
                    {
                        StatusCode = System.Net.HttpStatusCode.OK,
                        Content = new StringContent(
                            request.RequestUri!.ToString().Contains("/transactions")
                                ? transactionsResponse
                                : balanceResponse
                        ),
                    }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var balanceServiceMock = new Mock<IBalanceService>();
        balanceServiceMock
            .Setup(_ => _.CreateBalancesAsync(It.IsAny<Guid>(), It.IsAny<IBalanceCreateRequest>()))
            .ThrowsAsync(new InvalidOperationException("Balance persistence failed"));

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            balanceServiceMock.Object,
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().ContainSingle(e => e.Contains("LunchFlowAccountSyncException"));
        balanceServiceMock.Verify(
            _ => _.CreateBalancesAsync(helper.demoUser.Id, It.IsAny<IBalanceCreateRequest>()),
            Times.Once
        );
    }

    [Fact]
    public async Task SyncTransactionHistoryAsync_WhenOneAccountThrowsDuringSync_ShouldSyncRemainingAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var lunchFlowAccountFaker = new LunchFlowAccountFaker(helper.demoUser.Id);

        var accountBad = new Account
        {
            Name = "Bad Account",
            Type = "checking",
            InstitutionID = Guid.NewGuid(),
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.Accounts.Add(accountBad);

        var lunchFlowAccountBad = lunchFlowAccountFaker.Generate();
        lunchFlowAccountBad.LinkedAccountId = accountBad.ID;
        lunchFlowAccountBad.SyncID = "bad-account-id";
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccountBad);

        var accountValid = new Account
        {
            Name = "Valid Account",
            Type = "checking",
            InstitutionID = Guid.NewGuid(),
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.Accounts.Add(accountValid);

        var lunchFlowAccountValid = lunchFlowAccountFaker.Generate();
        lunchFlowAccountValid.LinkedAccountId = accountValid.ID;
        lunchFlowAccountValid.SyncID = "valid-account-id";
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccountValid);

        await helper.UserDataContext.SaveChangesAsync();

        var badTransactionsResponse =
            @"{
                ""transactions"": [
                    {
                        ""id"": ""txn-bad"",
                        ""account_id"": ""bad-account-id"",
                        ""amount"": -20.00,
                        ""currency"": ""USD"",
                        ""date"": ""not-a-date"",
                        ""merchant"": ""Broken Bank"",
                        ""description"": ""Bad"",
                        ""is_pending"": false
                    }
                ],
                ""total"": 1
            }";

        var validTransactionsResponse =
            @"{
                ""transactions"": [
                    {
                        ""id"": ""txn-valid"",
                        ""account_id"": ""valid-account-id"",
                        ""amount"": -50.00,
                        ""currency"": ""USD"",
                        ""date"": ""2024-01-15"",
                        ""merchant"": ""Good Store"",
                        ""description"": ""Purchase"",
                        ""is_pending"": false
                    }
                ],
                ""total"": 1
            }";

        var balanceResponse =
            @"{
                ""balance"": {
                    ""amount"": 1000.00,
                    ""currency"": ""USD""
                }
            }";

        var mockHttpMessageHandler = new Mock<HttpMessageHandler>();
        mockHttpMessageHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                (HttpRequestMessage request, CancellationToken token) =>
                {
                    var url = request.RequestUri!.ToString();
                    if (url.Contains("/transactions"))
                    {
                        var body = url.Contains("bad-account-id")
                            ? badTransactionsResponse
                            : validTransactionsResponse;
                        return new HttpResponseMessage
                        {
                            StatusCode = System.Net.HttpStatusCode.OK,
                            Content = new StringContent(body),
                        };
                    }
                    return new HttpResponseMessage
                    {
                        StatusCode = System.Net.HttpStatusCode.OK,
                        Content = new StringContent(balanceResponse),
                    };
                }
            );

        using var httpClient = new HttpClient(mockHttpMessageHandler.Object);
        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(httpClient)
            .Verifiable();

        var nowProviderMock = Mock.Of<INowProvider>();
        Mock.Get(nowProviderMock).Setup(_ => _.UtcNow).Returns(DateTime.UtcNow);
        Mock.Get(nowProviderMock).Setup(_ => _.Now).Returns(DateTime.Now);

        var transactionServiceMock = new Mock<ITransactionService>();

        var lunchFlowService = new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            Mock.Of<ILogger<ILunchFlowService>>(),
            nowProviderMock,
            Mock.Of<IAccountService>(),
            transactionServiceMock.Object,
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert: the valid account's transaction was still created
        transactionServiceMock.Verify(
            _ =>
                _.CreateTransactionAsync(
                    helper.demoUser,
                    It.Is<ITransactionCreateRequest>(r => r.SyncID == "txn-valid")
                ),
            Times.Once
        );

        // Assert: an error was reported for the bad account
        errors.Should().NotBeEmpty();
        errors.Should().Contain(e => e.Contains("LunchFlowAccountSyncException"));
    }
    #endregion

    #region Provider request failures
    public static TheoryData<Exception> RequestFailures =>
        new()
        {
            new HttpRequestException("Connection failed"),
            new TaskCanceledException("The request timed out."),
        };

    [Theory]
    [MemberData(nameof(RequestFailures))]
    public async Task RefreshAccountsAsync_WhenRequestFails_ShouldReturnError(Exception failure)
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "secret-api-key";
        await helper.UserDataContext.SaveChangesAsync();

        var loggerMock = new Mock<ILogger<ILunchFlowService>>();
        var lunchFlowService = CreateService(helper, _ => throw failure, loggerMock.Object);

        // Act
        var errors = await lunchFlowService.RefreshAccountsAsync(helper.demoUser.Id);

        // Assert
        errors.Should().Equal("LunchFlowAccountDataRetrievalError");
        AssertLogged(loggerMock, "LunchFlowRequestErrorLog", "secret-api-key");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task RefreshAccountsAsync_WhenStatusIsNotSuccess_ShouldReturnError(
        HttpStatusCode statusCode
    )
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "secret-api-key";
        await helper.UserDataContext.SaveChangesAsync();

        var loggerMock = new Mock<ILogger<ILunchFlowService>>();
        var lunchFlowService = CreateService(
            helper,
            _ => CreateResponse(statusCode, @"{ ""error"": ""Failed"" }"),
            loggerMock.Object
        );

        // Act
        var errors = await lunchFlowService.RefreshAccountsAsync(helper.demoUser.Id);

        // Assert
        errors.Should().Equal("LunchFlowAccountDataRetrievalError");
        AssertLogged(loggerMock, "LunchFlowRequestStatusErrorLog", "secret-api-key");
    }

    [Theory]
    [InlineData("/transactions", "LunchFlowTransactionDataRetrievalError [sync-id]")]
    [InlineData("/balance", "LunchFlowBalanceDataRetrievalError [sync-id]")]
    public async Task SyncTransactionHistoryAsync_WhenStatusIsNotSuccess_ShouldReturnError(
        string failingEndpoint,
        string expectedError
    )
    {
        // Arrange
        var helper = new TestHelper();
        helper.demoUser.LunchFlowApiKey = "valid-api-key";

        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.Accounts.Add(account);
        var lunchFlowAccount = new LunchFlowAccountFaker(helper.demoUser.Id).Generate();
        lunchFlowAccount.LinkedAccountId = account.ID;
        lunchFlowAccount.SyncID = "sync-id";
        helper.UserDataContext.LunchFlowAccounts.Add(lunchFlowAccount);
        await helper.UserDataContext.SaveChangesAsync();

        var lunchFlowService = CreateService(
            helper,
            request =>
                request.RequestUri!.AbsolutePath.EndsWith(failingEndpoint)
                    ? CreateResponse(HttpStatusCode.InternalServerError, "{}")
                    : CreateResponse(
                        HttpStatusCode.OK,
                        @"{ ""transactions"": [], ""balance"": { ""amount"": 1 } }"
                    )
        );

        // Act
        var errors = await lunchFlowService.SyncTransactionHistoryAsync(helper.demoUser.Id);

        // Assert
        errors.Should().Equal(expectedError);
    }

    [Fact]
    public async Task ConfigureApiKeyAsync_WhenRequestFails_ShouldThrowLocalizedException()
    {
        // Arrange
        var helper = new TestHelper();
        var lunchFlowService = CreateService(
            helper,
            _ => throw new HttpRequestException("Connection failed")
        );

        // Act & Assert
        await FluentActions
            .Invoking(() =>
                lunchFlowService.ConfigureApiKeyAsync(helper.demoUser.Id, "secret-api-key")
            )
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("LunchFlowApiKeyRequestError");
        helper.demoUser.LunchFlowApiKey.Should().NotBe("secret-api-key");
    }

    [Fact]
    public async Task ConfigureApiKeyAsync_WhenApiKeyIsNotAValidHeader_ShouldNotLogIt()
    {
        // Arrange
        var helper = new TestHelper();
        var loggerMock = new Mock<ILogger<ILunchFlowService>>();
        var lunchFlowService = CreateService(
            helper,
            _ => CreateResponse(HttpStatusCode.OK, "{}"),
            loggerMock.Object
        );

        // Act & Assert
        await FluentActions
            .Invoking(() =>
                lunchFlowService.ConfigureApiKeyAsync(helper.demoUser.Id, "secret-api-key\nnext")
            )
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("LunchFlowApiKeyRequestError");
        AssertLogged(loggerMock, "LunchFlowRequestErrorLog", "secret-api-key");
    }

    private static LunchFlowService CreateService(
        TestHelper helper,
        Func<HttpRequestMessage, HttpResponseMessage> respond,
        ILogger<ILunchFlowService>? logger = null
    )
    {
        var handlerMock = new Mock<HttpMessageHandler>();
        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .Returns(
                (HttpRequestMessage request, CancellationToken _) =>
                    Task.FromResult(respond(request))
            );

        var httpClientFactoryMock = new Mock<IHttpClientFactory>();
        httpClientFactoryMock
            .Setup(_ => _.CreateClient(string.Empty))
            .Returns(() => new HttpClient(handlerMock.Object));

        return new LunchFlowService(
            httpClientFactoryMock.Object,
            helper.UserDataContext,
            logger ?? Mock.Of<ILogger<ILunchFlowService>>(),
            Mock.Of<INowProvider>(),
            Mock.Of<IAccountService>(),
            Mock.Of<ITransactionService>(),
            Mock.Of<IBalanceService>(),
            Mock.Of<ILunchFlowAccountService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
    }

    private static HttpResponseMessage CreateResponse(HttpStatusCode statusCode, string body) =>
        new(statusCode) { Content = new StringContent(body) };

    private static void AssertLogged(
        Mock<ILogger<ILunchFlowService>> loggerMock,
        string logKey,
        string secret
    )
    {
        // Each log call's state and exception, which are all a provider could write out.
        var logged = loggerMock
            .Invocations.Select(i => $"{i.Arguments[2]} {i.Arguments[3]}")
            .ToList();

        logged.Should().Contain(message => message.Contains(logKey));
        logged.Should().NotContain(message => message.Contains(secret));
    }
    #endregion
}
