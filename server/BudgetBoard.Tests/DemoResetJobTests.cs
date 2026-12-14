using BudgetBoard.Service.Interfaces;
using BudgetBoard.WebAPI.Jobs;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Quartz;

namespace BudgetBoard.IntegrationTests;

public sealed class DemoResetJobTests
{
    [Fact]
    public async Task Execute_HoldsExclusiveDatabaseLocksDuringReset()
    {
        var applicationAndLongRunningLocksHeld = false;
        var locksReleased = false;
        var locksWereHeldDuringReset = false;
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        operationCoordinator
            .Setup(coordinator =>
                coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (CancellationToken _) =>
                {
                    applicationAndLongRunningLocksHeld = true;
                    return Task.FromResult<IAsyncDisposable>(
                        new TestAsyncDisposable(() =>
                        {
                            applicationAndLongRunningLocksHeld = false;
                            locksReleased = true;
                        })
                    );
                }
            );
        var demoSeedService = new Mock<IDemoSeedService>();
        demoSeedService
            .Setup(service => service.ResetAndSeedAsync())
            .Callback(() => locksWereHeldDuringReset = applicationAndLongRunningLocksHeld)
            .ReturnsAsync([]);
        var job = new DemoResetJob(
            NullLogger<DemoResetJob>.Instance,
            demoSeedService.Object,
            operationCoordinator.Object
        );

        await job.Execute(Mock.Of<IJobExecutionContext>(), CancellationToken.None);

        locksWereHeldDuringReset.Should().BeTrue();
        locksReleased.Should().BeTrue();
        operationCoordinator.Verify(
            coordinator =>
                coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        operationCoordinator.Verify(
            coordinator =>
                coordinator.AcquireLongRunningOperationIfAvailableAsync(
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    private sealed class TestAsyncDisposable(Action onDispose) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            onDispose();
            return ValueTask.CompletedTask;
        }
    }
}
