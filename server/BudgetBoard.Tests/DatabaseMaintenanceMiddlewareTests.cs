using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class DatabaseMaintenanceMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WhenEndpointAllowsMaintenance_InvokesNext()
    {
        var nextCalled = false;
        var middleware = CreateMiddleware(
            maintenanceMarkerExists: true,
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            }
        );
        var context = new DefaultHttpContext();
        context.SetEndpoint(
            new Endpoint(
                null,
                new EndpointMetadataCollection(new AllowDuringDatabaseMaintenanceAttribute()),
                "maintenance-allowed"
            )
        );

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task InvokeAsync_WhenEndpointDoesNotAllowMaintenance_ReturnsServiceUnavailable()
    {
        var nextCalled = false;
        var middleware = CreateMiddleware(
            maintenanceMarkerExists: true,
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            }
        );
        var context = new DefaultHttpContext();

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        context.Response.Headers.RetryAfter.ToString().Should().Be("5");
    }

    [Fact]
    public async Task InvokeAsync_WhenMaintenanceIsNotActive_InvokesNextForUnmarkedEndpoint()
    {
        var nextCalled = false;
        var middleware = CreateMiddleware(
            maintenanceMarkerExists: false,
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            }
        );

        await middleware.InvokeAsync(new DefaultHttpContext());

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_WhenMaintenanceStateCannotBeRead_FailsClosed()
    {
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        operationCoordinator
            .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
            .Throws(new IOException("Storage unavailable."));
        var nextCalled = false;
        var middleware = CreateMiddleware(
            operationCoordinator.Object,
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            }
        );
        var context = new DefaultHttpContext();

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        context.Response.Headers.RetryAfter.ToString().Should().Be("5");
    }

    [Fact]
    public async Task InvokeAsync_WhenMaintenanceStateCannotBeRead_AllowsMaintenanceEndpoint()
    {
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        operationCoordinator
            .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
            .Throws(new IOException("Storage unavailable."));
        var nextCalled = false;
        var middleware = CreateMiddleware(
            operationCoordinator.Object,
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            }
        );
        var context = new DefaultHttpContext();
        context.SetEndpoint(
            new Endpoint(
                null,
                new EndpointMetadataCollection(new AllowDuringDatabaseMaintenanceAttribute()),
                "maintenance-allowed"
            )
        );

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
    }

    private static DatabaseMaintenanceMiddleware CreateMiddleware(
        bool maintenanceMarkerExists,
        RequestDelegate next
    )
    {
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        operationCoordinator
            .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
            .Returns(maintenanceMarkerExists);
        return CreateMiddleware(operationCoordinator.Object, next);
    }

    private static DatabaseMaintenanceMiddleware CreateMiddleware(
        IDatabaseOperationCoordinator operationCoordinator,
        RequestDelegate next
    )
    {
        var localizer = new Mock<IStringLocalizer<ApiResponseStrings>>();
        localizer
            .Setup(strings => strings["DatabaseMaintenanceInProgress"])
            .Returns(
                new LocalizedString(
                    "DatabaseMaintenanceInProgress",
                    "Database maintenance is in progress."
                )
            );

        return new DatabaseMaintenanceMiddleware(
            next,
            operationCoordinator,
            localizer.Object,
            NullLogger<DatabaseMaintenanceMiddleware>.Instance
        );
    }
}
