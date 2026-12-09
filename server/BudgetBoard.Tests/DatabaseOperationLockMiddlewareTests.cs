using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Moq;
using System.Text.Json;

namespace BudgetBoard.IntegrationTests;

public sealed class DatabaseOperationLockMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WhenRestoreLockIsUnavailable_ReturnsRetryableServiceUnavailable()
    {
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
            localizer.Object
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
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        var middleware = new DatabaseOperationLockMiddleware(
            _ => Task.CompletedTask,
            operationCoordinator.Object,
            Mock.Of<IStringLocalizer<ApiResponseStrings>>()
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
}
