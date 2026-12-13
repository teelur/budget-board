using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Moq;
using System.Net;
using System.Threading.RateLimiting;
using System.Text.Json;

namespace BudgetBoard.IntegrationTests;

public sealed class DatabaseOperationLockMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WhenRestoreLockIsUnavailable_ReturnsRetryableServiceUnavailable()
    {
        using var requestLimiter = CreateRequestConcurrencyLimiter();
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        operationCoordinator
            .Setup(lockService =>
                lockService.TryAcquireApplicationRequestLockAsync(
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((IAsyncDisposable?)null);
        var localizer = new Mock<IStringLocalizer<ApiResponseStrings>>();
        localizer
            .Setup(strings => strings["DatabaseOperationInProgress"])
            .Returns(
                new LocalizedString(
                    "DatabaseOperationInProgress",
                    "The database is temporarily unavailable while a restore is in progress."
                )
            );
        var nextCalled = false;
        var middleware = new DatabaseOperationLockMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            operationCoordinator.Object,
            localizer.Object,
            requestLimiter
        );
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/accounts";
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        context.Response.Headers.RetryAfter.ToString().Should().Be("5");
        nextCalled.Should().BeFalse();
        context.Response.Body.Position = 0;
        using var problem = await JsonDocument.ParseAsync(
            context.Response.Body
        );
        problem.RootElement.GetProperty("title").GetString().Should().Contain("restore");
    }

    [Fact]
    public async Task InvokeAsync_HealthCheckDoesNotAcquireApplicationLock()
    {
        using var requestLimiter = CreateRequestConcurrencyLimiter();
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        var middleware = new DatabaseOperationLockMiddleware(
            _ => Task.CompletedTask,
            operationCoordinator.Object,
            Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
            requestLimiter
        );
        var context = new DefaultHttpContext();
        context.Request.Path = "/health";

        await middleware.InvokeAsync(context);

        operationCoordinator.Verify(
            lockService =>
                lockService.TryAcquireApplicationRequestLockAsync(
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task InvokeAsync_WhenPerIpConcurrencyLimitIsReached_DoesNotAcquireDatabaseLock()
    {
        using var requestLimiter = CreateRequestConcurrencyLimiter(permitLimit: 1);
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        operationCoordinator
            .Setup(coordinator =>
                coordinator.TryAcquireApplicationRequestLockAsync(
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((IAsyncDisposable?)new NoopAsyncDisposable());
        var nextStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseNext = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var middleware = new DatabaseOperationLockMiddleware(
            async _ =>
            {
                nextStarted.TrySetResult(true);
                await releaseNext.Task;
            },
            operationCoordinator.Object,
            Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
            requestLimiter
        );

        var firstRequest = middleware.InvokeAsync(CreateRequestContext());
        await nextStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var secondContext = CreateRequestContext();
        await middleware.InvokeAsync(secondContext);

        secondContext.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        secondContext.Response.Headers.RetryAfter.ToString().Should().Be("1");
        operationCoordinator.Verify(
            coordinator =>
                coordinator.TryAcquireApplicationRequestLockAsync(
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );

        releaseNext.TrySetResult(true);
        await firstRequest;
    }

    private static PartitionedRateLimiter<HttpContext> CreateRequestConcurrencyLimiter(
        int permitLimit = 16
    ) =>
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetConcurrencyLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = permitLimit,
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                }
            )
        );

    private static DefaultHttpContext CreateRequestContext()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/accounts";
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        return context;
    }

    private sealed class NoopAsyncDisposable : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
