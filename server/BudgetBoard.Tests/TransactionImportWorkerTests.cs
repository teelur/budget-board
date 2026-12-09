using BudgetBoard.WebAPI.Jobs;
using BudgetBoard.WebAPI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class TransactionImportWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_WhenBackupOwnsLongRunningLock_DoesNotClaimImportJobs()
    {
        var lockAttempted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        operationCoordinator
            .Setup(lockService =>
                lockService.TryAcquireLongRunningOperationIfAvailableAsync(
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<CancellationToken>(_ =>
                lockAttempted.TrySetResult(true)
            )
            .ReturnsAsync((IAsyncDisposable?)null);
        var serviceScopeFactory = new Mock<IServiceScopeFactory>();
        using var worker = new TransactionImportWorker(
            serviceScopeFactory.Object,
            NullLogger<TransactionImportWorker>.Instance,
            operationCoordinator.Object
        );

        await worker.StartAsync(CancellationToken.None);
        await lockAttempted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        operationCoordinator.Verify(
            lockService =>
                lockService.TryAcquireLongRunningOperationIfAvailableAsync(
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        serviceScopeFactory.Verify(factory => factory.CreateScope(), Times.Never);
    }
}
