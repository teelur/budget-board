using System.Data.Common;
using System.Text.Json;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class TransactionImportServiceTests
{
    [Fact]
    public async Task EnqueueAsync_ShouldPersistPayloadAndCounts()
    {
        var helper = new TestHelper();
        var now = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.UtcNow).Returns(now);
        var service = CreateService(helper, nowProvider.Object);
        var existingRowId = Guid.NewGuid();

        var response = await service.EnqueueAsync(
            helper.demoUser.Id,
            new TransactionImportRequest
            {
                Transactions =
                [
                    new TransactionImport
                    {
                        ID = existingRowId,
                        Account = "Checking",
                        Amount = 10,
                        Notes = "Imported note",
                    },
                    new TransactionImport { Account = "Checking", Amount = -5 },
                ],
                AccountNameToIDMap = [],
            }
        );

        var job = await helper.UserDataContext.TransactionImportJobs.FindAsync(response.ID);
        job.Should().NotBeNull();
        job!.Status.Should().Be(TransactionImportJobStatus.Pending);
        job.TotalCount.Should().Be(2);
        job.Payload.Should().NotBeNullOrWhiteSpace();

        var persistedRequest = JsonSerializer.Deserialize<TransactionImportRequest>(job.Payload);
        persistedRequest.Should().NotBeNull();
        persistedRequest!.Transactions.Should().OnlyContain(transaction => transaction.ID != null);
        persistedRequest.Transactions.First().ID.Should().Be(existingRowId);
        persistedRequest.Transactions.First().Notes.Should().Be("Imported note");
        persistedRequest.Transactions.Last().Notes.Should().BeNull();
        response.ProgressPercentage.Should().Be(0);
        response.CreatedAt.Should().Be(now);
    }

    [Fact]
    public async Task ReadStatusAsync_ShouldOnlyReturnJobsOwnedByUser()
    {
        var helper = new TestHelper();
        var service = CreateService(helper, Mock.Of<INowProvider>());
        var response = await service.EnqueueAsync(
            helper.demoUser.Id,
            new TransactionImportRequest()
        );

        var status = await service.ReadStatusAsync(helper.demoUser.Id, response.ID);
        var otherUserStatus = await service.ReadStatusAsync(Guid.NewGuid(), response.ID);

        status.Should().NotBeNull();
        otherUserStatus.Should().BeNull();
    }

    [Fact]
    public async Task RequestCancellationAsync_ShouldCancelPendingOwnedJob()
    {
        var helper = new TestHelper();
        var now = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var service = CreateService(helper, CreateNowProvider(now).Object);
        var job = AddJob(helper, [new TransactionImport { Account = "Checking" }]);

        var response = await service.RequestCancellationAsync(helper.demoUser.Id, job.ID);

        response.Should().NotBeNull();
        response!
            .Status.Should()
            .Be(EnumText<TransactionImportJobStatus>.From(TransactionImportJobStatus.Cancelled));
        response.CancellationRequested.Should().BeTrue();
        response.CompletedAt.Should().Be(now);
        var cancelledJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID);
        cancelledJob!.Status.Should().Be(TransactionImportJobStatus.Cancelled);
    }

    [Fact]
    public async Task RequestCancellationAsync_ShouldNotCancelJobOwnedByAnotherUser()
    {
        var helper = new TestHelper();
        var service = CreateService(helper, Mock.Of<INowProvider>());
        var job = AddJob(helper, [new TransactionImport { Account = "Checking" }]);

        var response = await service.RequestCancellationAsync(Guid.NewGuid(), job.ID);

        response.Should().BeNull();
        job.Status.Should().Be(TransactionImportJobStatus.Pending);
    }

    [Fact]
    public async Task EnqueueAsync_WithSameIdempotencyKey_ShouldReturnExistingJob()
    {
        var helper = new TestHelper();
        var service = CreateService(helper, Mock.Of<INowProvider>());
        var request = new TransactionImportRequest
        {
            Transactions = [new TransactionImport { Account = "Checking" }],
        };

        var firstResponse = await service.EnqueueAsync(helper.demoUser.Id, request, "import-1");
        var secondResponse = await service.EnqueueAsync(helper.demoUser.Id, request, " import-1 ");

        secondResponse.ID.Should().Be(firstResponse.ID);
        helper.UserDataContext.TransactionImportJobs.Should().ContainSingle();
    }

    [Fact]
    public async Task EnqueueAsync_WhenInsertLosesIdempotencyRace_ShouldReturnExistingJob()
    {
        const string idempotencyKey = "import-1";
        var connectionString =
            "Data Source=file:transaction-import-idempotency?mode=memory&cache=shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var competingConnection = new SqliteConnection(connectionString);
        await competingConnection.OpenAsync();

        var competingJob = new TransactionImportJob
        {
            UserID = Guid.NewGuid(),
            Status = TransactionImportJobStatus.Pending,
            Payload = JsonSerializer.Serialize(new TransactionImportRequest()),
            IdempotencyKey = idempotencyKey,
            CreatedAt = DateTime.UtcNow,
        };
        var raceInterceptor = new RaceCreatingSaveChangesInterceptor(async () =>
        {
            var competingOptions = new DbContextOptionsBuilder<UserDataContext>()
                .UseSqlite(competingConnection)
                .Options;
            await using var competingContext = new UserDataContext(competingOptions);
            competingContext.TransactionImportJobs.Add(competingJob);
            await competingContext.SaveChangesAsync();
        });
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(connection)
            .AddInterceptors(raceInterceptor, new SqliteImportClaimInterceptor())
            .Options;
        await using var context = new UserDataContext(options);
        context.Database.EnsureCreated();
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        await context.SaveChangesAsync();
        competingJob.UserID = user.Id;
        raceInterceptor.Enabled = true;

        var service = new TransactionImportService(
            context,
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<TransactionImportService>>(),
            Mock.Of<INotificationDispatcher>(),
            TestHelper.CreateMockNotificationActivityService()
        );

        var response = await service.EnqueueAsync(
            user.Id,
            new TransactionImportRequest(),
            idempotencyKey
        );

        response.ID.Should().Be(competingJob.ID);
        context.TransactionImportJobs.Should().ContainSingle();
    }

    [Fact]
    public async Task EnqueueAsync_WithOversizedIdempotencyKey_ShouldRejectBeforePersisting()
    {
        var helper = new TestHelper();
        var service = CreateService(helper, Mock.Of<INowProvider>());
        var oversizedKey = new string('k', TransactionImportJob.MaxIdempotencyKeyLength + 1);

        var act = () =>
            service.EnqueueAsync(helper.demoUser.Id, new TransactionImportRequest(), oversizedKey);

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage(
                $"TransactionImportIdempotencyKeyTooLongError [{TransactionImportJob.MaxIdempotencyKeyLength}]"
            );
        helper.UserDataContext.TransactionImportJobs.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessNextAsync_WhenNoPendingJobs_ShouldReturnFalse()
    {
        var helper = new TestHelper();
        var service = CreateService(helper, Mock.Of<INowProvider>());

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessNextAsync_WhenJobCompletes_ShouldProcessBatchesAndUpdateProgress()
    {
        var helper = new TestHelper();
        var now = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var nowProvider = CreateNowProvider(now);
        var importServiceMock = new Mock<ITransactionService>();
        var service = CreateService(helper, nowProvider.Object, importServiceMock.Object);
        var job = AddJob(helper, CreateTransactions(101));

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeTrue();
        importServiceMock.Verify(
            transactionService =>
                transactionService.ImportTransactionsAsync(
                    helper.demoUser.Id,
                    It.IsAny<ITransactionImportRequest>()
                ),
            Times.Exactly(2)
        );

        var completedJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID);
        completedJob.Should().NotBeNull();
        completedJob!.Status.Should().Be(TransactionImportJobStatus.Completed);
        completedJob.ProcessedCount.Should().Be(101);
        completedJob.SucceededCount.Should().Be(101);
        completedJob.FailedCount.Should().Be(0);
        completedJob.CompletedAt.Should().Be(now);
        completedJob.LeaseExpiresAt.Should().BeNull();
        completedJob.LastHeartbeatAt.Should().BeNull();
    }

    [Fact]
    public async Task ProcessNextAsync_WhenCancellationIsRequestedAfterBatch_ShouldCancelJob()
    {
        var helper = new TestHelper();
        var now = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var nowProvider = CreateNowProvider(now);
        var importServiceMock = new Mock<ITransactionService>();
        var notifications = new Mock<INotificationDispatcher>();
        var service = CreateService(
            helper,
            nowProvider.Object,
            importServiceMock.Object,
            notifications.Object
        );
        var job = AddJob(helper, CreateTransactions(101));
        importServiceMock
            .Setup(transactionService =>
                transactionService.ImportTransactionsAsync(
                    helper.demoUser.Id,
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .Callback(() =>
            {
                if (job.CancellationRequestedAt is null)
                {
                    job.CancellationRequestedAt = now;
                    helper.UserDataContext.SaveChanges();
                }
            })
            .Returns(Task.CompletedTask);

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeTrue();
        var cancelledJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID);
        cancelledJob.Should().NotBeNull();
        cancelledJob!.Status.Should().Be(TransactionImportJobStatus.Cancelled);
        cancelledJob.ProcessedCount.Should().Be(100);
        cancelledJob.CompletedAt.Should().Be(now);
        cancelledJob.LeaseExpiresAt.Should().BeNull();
        notifications.Verify(n => n.DispatchAsync(It.IsAny<NotificationEvent>()), Times.Never);
        importServiceMock.Verify(
            transactionService =>
                transactionService.ImportTransactionsAsync(
                    helper.demoUser.Id,
                    It.IsAny<ITransactionImportRequest>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task ProcessNextAsync_WhenBatchFails_ShouldRetryRowsAndCompleteWithErrors()
    {
        var helper = new TestHelper();
        var nowProvider = CreateNowProvider(new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc));
        var importServiceMock = new Mock<ITransactionService>();
        importServiceMock
            .Setup(transactionService =>
                transactionService.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .Returns<Guid, ITransactionImportRequest>(
                (_, request) =>
                {
                    var transactions = request.Transactions.ToList();
                    if (transactions.Count != 1 || transactions[0].Amount == 2)
                    {
                        throw new InvalidOperationException("Invalid imported row");
                    }

                    return Task.CompletedTask;
                }
            );
        var notifications = new Mock<INotificationDispatcher>();
        var service = CreateService(
            helper,
            nowProvider.Object,
            importServiceMock.Object,
            notifications.Object
        );
        var job = AddJob(
            helper,
            [
                new TransactionImport { Account = "Checking", Amount = 1 },
                new TransactionImport { Account = "Checking", Amount = 2 },
            ]
        );

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeTrue();
        var completedJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID);
        completedJob.Should().NotBeNull();
        completedJob!.Status.Should().Be(TransactionImportJobStatus.CompletedWithErrors);
        completedJob.ProcessedCount.Should().Be(2);
        completedJob.SucceededCount.Should().Be(1);
        completedJob.FailedCount.Should().Be(1);
        completedJob.ErrorMessage.Should().StartWith("TransactionImportRowError [2, ");
        notifications.Verify(
            n =>
                n.DispatchAsync(
                    It.Is<NotificationEvent>(e =>
                        e.UserId == helper.demoUser.Id
                        && e.Type == NotificationEventTypes.ImportFailed
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task ProcessNextAsync_WhenMoreThanTenRowsFail_ShouldLimitErrorSummary()
    {
        var helper = new TestHelper();
        var importServiceMock = new Mock<ITransactionService>();
        importServiceMock
            .Setup(transactionService =>
                transactionService.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("Invalid imported row"));
        var service = CreateService(helper, Mock.Of<INowProvider>(), importServiceMock.Object);
        var job = AddJob(helper, CreateTransactions(11));

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeTrue();
        var completedJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID);
        completedJob.Should().NotBeNull();
        completedJob!.Status.Should().Be(TransactionImportJobStatus.CompletedWithErrors);
        completedJob.ProcessedCount.Should().Be(11);
        completedJob.SucceededCount.Should().Be(0);
        completedJob.FailedCount.Should().Be(11);
        completedJob.ErrorMessage.Should().NotBeNull();
        completedJob.ErrorMessage!.Should().Contain("TransactionImportRowError [10, ");
        completedJob.ErrorMessage.Should().NotContain("TransactionImportRowError [11, ");
    }

    [Fact]
    public async Task ProcessNextAsync_WhenPayloadIsInvalid_ShouldMarkJobFailed()
    {
        var helper = new TestHelper();
        var now = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var nowProvider = CreateNowProvider(now);
        var notifications = new Mock<INotificationDispatcher>();
        notifications
            .Setup(n => n.DispatchAsync(It.IsAny<NotificationEvent>()))
            .ThrowsAsync(new InvalidOperationException("delivery failed"));
        var service = CreateService(
            helper,
            nowProvider.Object,
            notificationDispatcher: notifications.Object
        );
        var job = AddJob(helper, [], "null");

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeTrue();
        var failedJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID);
        failedJob.Should().NotBeNull();
        failedJob!.Status.Should().Be(TransactionImportJobStatus.Failed);
        failedJob
            .ErrorMessage.Should()
            .Be("NotificationUnexpectedImportError [InvalidOperationException]");
        failedJob.CompletedAt.Should().Be(now);
        failedJob.LeaseExpiresAt.Should().BeNull();
        failedJob.LastHeartbeatAt.Should().BeNull();
        notifications.Verify(
            n =>
                n.DispatchAsync(
                    It.Is<NotificationEvent>(e =>
                        e.UserId == helper.demoUser.Id
                        && e.Type == NotificationEventTypes.ImportFailed
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task ReadStatusAsync_WhenRowFailsUnexpectedly_ShouldNotExposeExceptionDetails()
    {
        var helper = new TestHelper();
        var exception = new DbUpdateException("duplicate key violates constraint PK_Transaction");
        var importService = new Mock<ITransactionService>();
        importService
            .Setup(service =>
                service.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .ThrowsAsync(exception);
        var logger = new Mock<ILogger<TransactionImportService>>();
        var service = CreateService(
            helper,
            Mock.Of<INowProvider>(),
            importService.Object,
            logger: logger.Object
        );
        var job = AddJob(helper, CreateTransactions(11));

        await service.ProcessNextAsync(CancellationToken.None);
        var status = await service.ReadStatusAsync(helper.demoUser.Id, job.ID);

        status!.ErrorMessage.Should().Contain("NotificationUnexpectedImportError");
        status.ErrorMessage.Should().NotContain(exception.Message);
        // One warning for the failed batch and one for each row, including rows left out of the summary.
        logger.Verify(
            log =>
                log.Log(
                    LogLevel.Warning,
                    It.IsAny<EventId>(),
                    It.IsAny<It.IsAnyType>(),
                    exception,
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()
                ),
            Times.Exactly(12)
        );
    }

    [Fact]
    public async Task ProcessNextAsync_WhenRowsFail_IncludesErrorSummaryAndDetails()
    {
        var helper = new TestHelper();
        var notifications = new Mock<INotificationDispatcher>();
        NotificationEvent? notification = null;
        notifications
            .Setup(dispatcher => dispatcher.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Callback<NotificationEvent>(eventData => notification = eventData)
            .Returns(Task.CompletedTask);
        var importService = new Mock<ITransactionService>();
        importService
            .Setup(service =>
                service.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .ThrowsAsync(new BudgetBoardServiceException("Invalid imported row"));
        var service = CreateService(
            helper,
            Mock.Of<INowProvider>(),
            transactionService: importService.Object,
            notificationDispatcher: notifications.Object
        );
        var job = AddJob(helper, [new TransactionImport { Account = "Checking", Amount = 1 }]);

        await service.ProcessNextAsync(CancellationToken.None);

        var failedJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID);
        failedJob!.Status.Should().Be(TransactionImportJobStatus.CompletedWithErrors);
        failedJob.ErrorMessage.Should().Be("TransactionImportRowError [1, Invalid imported row]");
        notification.Should().NotBeNull();
        notification!.Message.Should().Be("NotificationImportFailureWithErrorCount [1]");
        notification
            .FinancialDetails.Should()
            .Be("TransactionImportRowError [1, Invalid imported row]");
        notifications.Verify(
            dispatcher =>
                dispatcher.DispatchAsync(
                    It.Is<NotificationEvent>(notification =>
                        notification.UserId == helper.demoUser.Id
                        && notification.Type == NotificationEventTypes.ImportFailed
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task ProcessNextAsync_WhenCancelledDuringProcessing_ShouldThrowCancellation()
    {
        var helper = new TestHelper();
        using var cancellationSource = new CancellationTokenSource();
        var importServiceMock = new Mock<ITransactionService>();
        importServiceMock
            .Setup(transactionService =>
                transactionService.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .Callback(() => cancellationSource.Cancel())
            .Returns(Task.CompletedTask);
        var service = CreateService(helper, Mock.Of<INowProvider>(), importServiceMock.Object);
        AddJob(helper, [new TransactionImport { Account = "Checking", Amount = 1 }]);

        var act = () => service.ProcessNextAsync(cancellationSource.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ProcessNextAsync_ShouldRequeueExpiredRunningJobs()
    {
        var helper = new TestHelper();
        var now = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var nowProvider = CreateNowProvider(now);
        var service = CreateService(helper, nowProvider.Object);
        var expiredJob = new TransactionImportJob
        {
            UserID = helper.demoUser.Id,
            Status = TransactionImportJobStatus.Running,
            Payload = JsonSerializer.Serialize(new TransactionImportRequest()),
            TotalCount = 0,
            CreatedAt = now.AddMinutes(-20),
            LeaseExpiresAt = now.AddMinutes(-1),
            LastHeartbeatAt = now.AddMinutes(-11),
        };
        helper.UserDataContext.TransactionImportJobs.Add(expiredJob);
        await helper.UserDataContext.SaveChangesAsync();

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeTrue();
        var completedJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(
            expiredJob.ID
        );
        completedJob!.Status.Should().Be(TransactionImportJobStatus.Completed);
        completedJob.AttemptCount.Should().Be(1);
    }

    [Fact]
    public async Task ProcessNextAsync_ShouldFinalizeExpiredCancelledJobs()
    {
        var helper = new TestHelper();
        var now = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var job = new TransactionImportJob
        {
            UserID = helper.demoUser.Id,
            Status = TransactionImportJobStatus.Running,
            Payload = JsonSerializer.Serialize(new TransactionImportRequest()),
            TotalCount = 0,
            CreatedAt = now.AddMinutes(-20),
            CancellationRequestedAt = now.AddMinutes(-1),
            LeaseExpiresAt = now.AddSeconds(-1),
            LastHeartbeatAt = now.AddMinutes(-11),
        };
        helper.UserDataContext.TransactionImportJobs.Add(job);
        await helper.UserDataContext.SaveChangesAsync();
        var service = CreateService(helper, CreateNowProvider(now).Object);

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeFalse();
        var cancelledJob = await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID);
        cancelledJob!.Status.Should().Be(TransactionImportJobStatus.Cancelled);
        cancelledJob.CompletedAt.Should().Be(now);
        cancelledJob.LeaseExpiresAt.Should().BeNull();
    }

    [Fact]
    public async Task ProcessNextAsync_WhenJobDisappearsWhileHandlingFailure_ShouldRethrowMissingJobError()
    {
        var helper = new TestHelper();
        var job = AddJob(helper, [new TransactionImport { Account = "Checking" }]);
        var importServiceMock = new Mock<ITransactionService>();
        importServiceMock
            .Setup(transactionService =>
                transactionService.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .Callback(() => RemoveJob(helper, job.ID))
            .ThrowsAsync(new InvalidOperationException("Import failed"));
        var service = CreateService(helper, Mock.Of<INowProvider>(), importServiceMock.Object);

        var act = () => service.ProcessNextAsync(CancellationToken.None);

        await act.Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage($"Transaction import job {job.ID} was not found.");
    }

    [Fact]
    public async Task ProcessNextAsync_WhenJobDisappearsWhileUpdatingProgress_ShouldRethrowMissingJobError()
    {
        var helper = new TestHelper();
        var job = AddJob(helper, [new TransactionImport { Account = "Checking" }]);
        var importServiceMock = new Mock<ITransactionService>();
        importServiceMock
            .Setup(transactionService =>
                transactionService.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .Callback(() => RemoveJob(helper, job.ID))
            .Returns(Task.CompletedTask);
        var service = CreateService(helper, Mock.Of<INowProvider>(), importServiceMock.Object);

        var act = () => service.ProcessNextAsync(CancellationToken.None);

        await act.Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage($"Transaction import job {job.ID} was not found.");
    }

    [Fact]
    public async Task ProcessNextAsync_WhenJobDisappearsWhileCompleting_ShouldRethrowMissingJobError()
    {
        var helper = new TestHelper();
        var job = AddJob(helper, [new TransactionImport { Account = "Checking" }]);
        var currentTime = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var nowProvider = new Mock<INowProvider>();
        var utcNowCalls = 0;
        nowProvider
            .Setup(provider => provider.UtcNow)
            .Returns(() =>
            {
                utcNowCalls++;
                if (utcNowCalls == 2)
                {
                    RemoveJobWithoutSaving(helper, job.ID);
                }

                return currentTime;
            });
        var service = CreateService(helper, nowProvider.Object, Mock.Of<ITransactionService>());

        var act = () => service.ProcessNextAsync(CancellationToken.None);

        await act.Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage($"Transaction import job {job.ID} was not found.");
    }

    [Fact]
    public async Task ProcessNextAsync_WithRelationalProvider_ShouldClaimAndCompleteJob()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = CreateSqliteContext(connection);
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var now = new DateTime(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
        var nowProvider = CreateNowProvider(now);
        var service = new TransactionImportService(
            context,
            Mock.Of<ITransactionService>(),
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<TransactionImportService>>(),
            Mock.Of<INotificationDispatcher>(),
            TestHelper.CreateMockNotificationActivityService()
        );
        var job = new TransactionImportJob
        {
            UserID = user.Id,
            Status = TransactionImportJobStatus.Pending,
            Payload = JsonSerializer.Serialize(new TransactionImportRequest()),
            CreatedAt = now,
        };
        context.TransactionImportJobs.Add(job);
        await context.SaveChangesAsync();

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeTrue();
        var completedJob = await context.TransactionImportJobs.FindAsync(job.ID);
        completedJob!.Status.Should().Be(TransactionImportJobStatus.Completed);
        completedJob.AttemptCount.Should().Be(1);
    }

    [Fact]
    public async Task ProcessNextAsync_WithRelationalProviderAndNoJobs_ShouldReturnFalse()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = CreateSqliteContext(connection);
        var service = new TransactionImportService(
            context,
            Mock.Of<ITransactionService>(),
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<TransactionImportService>>(),
            Mock.Of<INotificationDispatcher>(),
            TestHelper.CreateMockNotificationActivityService()
        );

        var result = await service.ProcessNextAsync(CancellationToken.None);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task EnqueueAsync_WhenSaveFailsAndNoJobHasTheKey_ShouldRethrow()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var failure = new FailingSaveInterceptor();
        await using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>()
                .UseSqlite(connection)
                .AddInterceptors(failure)
                .Options
        );
        context.Database.EnsureCreated();
        var service = CreateService(context, Mock.Of<ITransactionService>());
        failure.Enabled = true;

        var enqueue = () =>
            service.EnqueueAsync(Guid.NewGuid(), new TransactionImportRequest(), "key");

        await enqueue.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task RequestCancellationAsync_WhenJobIsFinished_ShouldLeaveItUnchanged()
    {
        var helper = new TestHelper();
        var service = CreateService(helper, Mock.Of<INowProvider>());
        var job = AddJob(helper, []);
        job.Status = TransactionImportJobStatus.Completed;
        await helper.UserDataContext.SaveChangesAsync();

        var response = await service.RequestCancellationAsync(helper.demoUser.Id, job.ID);

        response!.CancellationRequested.Should().BeFalse();
        job.Status.Should().Be(TransactionImportJobStatus.Completed);
    }

    [Fact]
    public async Task ProcessNextAsync_WhenPendingJobWasAlreadyCancelled_ShouldCancelIt()
    {
        var helper = new TestHelper();
        var service = CreateService(helper, Mock.Of<INowProvider>());
        var job = AddJob(helper, []);
        job.CancellationRequestedAt = DateTime.UtcNow;
        await helper.UserDataContext.SaveChangesAsync();

        await service.ProcessNextAsync(CancellationToken.None);

        (await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID))!
            .Status.Should()
            .Be(TransactionImportJobStatus.Cancelled);
    }

    [Fact]
    public async Task ProcessNextAsync_WhenJobFinishesElsewhereBeforeCancelling_ShouldKeepItsStatus()
    {
        var helper = new TestHelper();
        var job = AddJob(helper, CreateTransactions(1));
        var transactionService = new Mock<ITransactionService>();
        transactionService
            .Setup(s =>
                s.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .Returns(async () =>
            {
                var running = (await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID))!;
                running.Status = TransactionImportJobStatus.Completed;
                running.CancellationRequestedAt = DateTime.UtcNow;
                await helper.UserDataContext.SaveChangesAsync();
            });
        var service = CreateService(helper, Mock.Of<INowProvider>(), transactionService.Object);

        await service.ProcessNextAsync(CancellationToken.None);

        (await helper.UserDataContext.TransactionImportJobs.FindAsync(job.ID))!
            .Status.Should()
            .Be(TransactionImportJobStatus.Completed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProcessNextAsync_WithRelationalProvider_WhenCancelRacesCompletion(
        bool jobDisappears
    )
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = CreateSqliteContext(connection);
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        var job = new TransactionImportJob
        {
            UserID = user.Id,
            Status = TransactionImportJobStatus.Pending,
            Payload = JsonSerializer.Serialize(new TransactionImportRequest()),
            CreatedAt = DateTime.UtcNow,
        };
        context.TransactionImportJobs.Add(job);
        await context.SaveChangesAsync();

        // The scope opens after the job is claimed and before it is completed.
        var notifications = new Mock<INotificationActivityService>();
        notifications
            .Setup(n => n.BeginAsync(user.Id))
            .Returns(async () =>
            {
                var jobs = context.TransactionImportJobs.Where(j => j.ID == job.ID);
                if (jobDisappears)
                {
                    await jobs.ExecuteDeleteAsync();
                }
                else
                {
                    await jobs.ExecuteUpdateAsync(s =>
                        s.SetProperty(j => j.CancellationRequestedAt, DateTime.UtcNow)
                    );
                }
                return Mock.Of<INotificationActivityScope>();
            });
        var service = CreateService(context, Mock.Of<ITransactionService>(), notifications.Object);

        var process = () => service.ProcessNextAsync(CancellationToken.None);

        if (jobDisappears)
        {
            await process.Should().ThrowAsync<InvalidOperationException>();
            return;
        }
        await process();
        (await context.TransactionImportJobs.AsNoTracking().SingleAsync())
            .Status.Should()
            .Be(TransactionImportJobStatus.Cancelled);
    }

    [Fact]
    public async Task ProcessNextAsync_WhenFailureCheckFails_ShouldStillSucceed()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>()
                .UseSqlite(connection)
                .AddInterceptors(
                    new SqliteImportClaimInterceptor(),
                    new FailingFailureCountInterceptor()
                )
                .Options
        );
        context.Database.EnsureCreated();
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        context.TransactionImportJobs.Add(
            new TransactionImportJob
            {
                UserID = user.Id,
                Status = TransactionImportJobStatus.Pending,
                Payload = JsonSerializer.Serialize(
                    new TransactionImportRequest { Transactions = CreateTransactions(1) }
                ),
                TotalCount = 1,
                CreatedAt = DateTime.UtcNow,
            }
        );
        await context.SaveChangesAsync();
        var transactionService = new Mock<ITransactionService>();
        transactionService
            .Setup(s =>
                s.ImportTransactionsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<ITransactionImportRequest>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("bad row"));
        var service = CreateService(context, transactionService.Object);

        var processed = await service.ProcessNextAsync(CancellationToken.None);

        processed.Should().BeTrue();
        (await context.TransactionImportJobs.AsNoTracking().SingleAsync())
            .Status.Should()
            .Be(TransactionImportJobStatus.CompletedWithErrors);
    }

    private static TransactionImportService CreateService(
        UserDataContext context,
        ITransactionService transactionService,
        INotificationActivityService? notificationActivityService = null
    ) =>
        new(
            context,
            transactionService,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<TransactionImportService>>(),
            Mock.Of<INotificationDispatcher>(),
            notificationActivityService ?? TestHelper.CreateMockNotificationActivityService()
        );

    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) =>
            Enabled
                ? throw new DbUpdateException("save failed")
                : base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private sealed class FailingFailureCountInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        ) =>
            command.CommandText.StartsWith("SELECT \"t\".\"FailedCount\"", StringComparison.Ordinal)
                ? throw new InvalidOperationException("query failed")
                : base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    private static TransactionImportService CreateService(
        TestHelper helper,
        INowProvider nowProvider,
        ITransactionService? transactionService = null,
        INotificationDispatcher? notificationDispatcher = null,
        ILogger<TransactionImportService>? logger = null
    )
    {
        return new TransactionImportService(
            helper.UserDataContext,
            transactionService ?? Mock.Of<ITransactionService>(),
            nowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            logger ?? Mock.Of<ILogger<TransactionImportService>>(),
            notificationDispatcher ?? Mock.Of<INotificationDispatcher>(),
            TestHelper.CreateMockNotificationActivityService()
        );
    }

    private static Mock<INowProvider> CreateNowProvider(DateTime now)
    {
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.UtcNow).Returns(now);
        return nowProvider;
    }

    private static TransactionImportJob AddJob(
        TestHelper helper,
        IEnumerable<TransactionImport> transactions,
        string? payload = null
    )
    {
        var transactionList = transactions.ToList();
        var job = new TransactionImportJob
        {
            UserID = helper.demoUser.Id,
            Status = TransactionImportJobStatus.Pending,
            Payload =
                payload
                ?? JsonSerializer.Serialize(
                    new TransactionImportRequest { Transactions = transactionList }
                ),
            TotalCount = transactionList.Count,
            CreatedAt = DateTime.UtcNow,
        };
        helper.UserDataContext.TransactionImportJobs.Add(job);
        helper.UserDataContext.SaveChanges();
        return job;
    }

    private static IReadOnlyList<TransactionImport> CreateTransactions(int count) =>
        Enumerable
            .Range(1, count)
            .Select(index => new TransactionImport { Account = "Checking", Amount = index })
            .ToList();

    private static UserDataContext CreateSqliteContext(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteImportClaimInterceptor())
            .Options;
        var context = new UserDataContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    private static void RemoveJob(TestHelper helper, Guid jobId)
    {
        RemoveJobWithoutSaving(helper, jobId);
        helper.UserDataContext.SaveChanges();
    }

    private static void RemoveJobWithoutSaving(TestHelper helper, Guid jobId)
    {
        var job = helper.UserDataContext.TransactionImportJobs.SingleOrDefault(importJob =>
            importJob.ID == jobId
        );
        if (job is not null)
        {
            helper.UserDataContext.TransactionImportJobs.Remove(job);
        }
    }

    private sealed class SqliteImportClaimInterceptor : DbCommandInterceptor
    {
        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result
        )
        {
            RemovePostgresLockSyntax(command);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            RemovePostgresLockSyntax(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private static void RemovePostgresLockSyntax(DbCommand command)
        {
            command.CommandText = command.CommandText.Replace(
                "FOR UPDATE SKIP LOCKED",
                string.Empty,
                StringComparison.OrdinalIgnoreCase
            );
        }
    }

    private sealed class RaceCreatingSaveChangesInterceptor(Func<Task> createCompetingJob)
        : SaveChangesInterceptor
    {
        private int competingJobCreated;

        public bool Enabled { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (Enabled && Interlocked.Exchange(ref competingJobCreated, 1) == 0)
            {
                await createCompetingJob();
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
