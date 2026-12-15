using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Jobs;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Quartz;

namespace BudgetBoard.IntegrationTests;

public class SyncBackgroundJobTests
{
    [Fact]
    public async Task Execute_WhenUserIsDisabled_SkipsSync()
    {
        var helper = new TestHelper();
        var disabledUser = helper.demoUser;
        disabledUser.IsDisabled = true;
        var enabledUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "enabled" };
        helper.UserDataContext.Users.Add(enabledUser);
        await helper.UserDataContext.SaveChangesAsync();

        var syncService = new Mock<ISyncService>();
        syncService
            .Setup(service => service.SyncAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Array.Empty<SyncError>());
        var job = new SyncBackgroundJob(
            NullLogger<SyncBackgroundJob>.Instance,
            helper.UserDataContext,
            syncService.Object,
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            CreateOperationCoordinator(CreateBackupCatalogStore())
        );

        await job.Execute(Mock.Of<IJobExecutionContext>(), CancellationToken.None);

        syncService.Verify(service => service.SyncAsync(enabledUser.Id), Times.Once);
        syncService.Verify(service => service.SyncAsync(disabledUser.Id), Times.Never);
    }

    [Fact]
    public async Task Execute_WhenSyncReturnsErrors_LogsAnErrorOutcomeInsteadOfSuccess()
    {
        var helper = new TestHelper();
        var syncService = new Mock<ISyncService>();
        syncService
            .Setup(service => service.SyncAsync(helper.demoUser.Id))
            .ReturnsAsync([new SyncError("SimpleFIN", "No credentials provided")]);
        var logger = new Mock<ILogger<SyncBackgroundJob>>();
        var job = new SyncBackgroundJob(
            logger.Object,
            helper.UserDataContext,
            syncService.Object,
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            CreateOperationCoordinator(CreateBackupCatalogStore())
        );

        await job.Execute(Mock.Of<IJobExecutionContext>(), CancellationToken.None);

        var logMessages = logger.Invocations
            .Where(invocation => invocation.Method.Name == nameof(ILogger.Log))
            .Select(invocation => invocation.Arguments[2]?.ToString())
            .ToArray();
        logMessages.Should().Contain(message =>
            message != null
            && message.Contains("SyncBackgroundJobCompletedWithErrorsLog")
        );
        logMessages.Should().NotContain(message =>
            message != null
            && (
                message.Contains("SyncBackgroundJobSuccessLog")
                || message.Contains(helper.demoUser.Id.ToString())
                || (
                    !string.IsNullOrEmpty(helper.demoUser.Email)
                    && message.Contains(helper.demoUser.Email)
                )
            )
        );
    }

    [Fact]
    public async Task Execute_WhenMaintenanceIsActive_SkipsSync()
    {
        var helper = new TestHelper();
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        var backupCatalogStore = new DatabaseBackupCatalogStore(new DatabaseBackupOptions
        {
            DirectoryPath = directory,
        });
        var operationCoordinator = CreateOperationCoordinator(backupCatalogStore);
        var syncService = new Mock<ISyncService>();
        var job = new SyncBackgroundJob(
            NullLogger<SyncBackgroundJob>.Instance,
            helper.UserDataContext,
            syncService.Object,
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            operationCoordinator
        );

        try
        {
            await backupCatalogStore.WriteMaintenanceMarkerAsync(
                new DatabaseBackupMaintenanceMarker(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow
                ),
                CancellationToken.None
            );
            await job.Execute(Mock.Of<IJobExecutionContext>(), CancellationToken.None);

            syncService.Verify(service => service.SyncAsync(It.IsAny<Guid>()), Times.Never);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static DatabaseBackupCatalogStore CreateBackupCatalogStore() =>
        new(new DatabaseBackupOptions
        {
            DirectoryPath = Path.Combine(
                Path.GetTempPath(),
                $"budget-board-backups-{Guid.NewGuid():N}"
            ),
        });

    private static IDatabaseOperationCoordinator CreateOperationCoordinator(
        DatabaseBackupCatalogStore backupCatalogStore
    )
    {
        var operationLock = new Mock<IDatabaseOperationLock>();
        operationLock
            .Setup(lockService =>
                lockService.AcquireSharedAsync(
                    DatabaseOperationLockScope.LongRunningOperations,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new NoopAsyncDisposable());
        return new DatabaseOperationCoordinator(operationLock.Object, backupCatalogStore);
    }

    private sealed class NoopAsyncDisposable : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
