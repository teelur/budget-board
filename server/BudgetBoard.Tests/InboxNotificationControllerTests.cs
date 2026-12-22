using System.Security.Claims;
using BudgetBoard.Database.Models;
using BudgetBoard.WebAPI.Controllers;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class InboxNotificationControllerTests
{
    [Fact]
    public async Task UpdateCheck_RequiresIdentityAndValidVersion_AndUsesAuthenticatedUser()
    {
        var userId = Guid.NewGuid();
        var service = new Mock<IAppUpdateNotificationService>();
        var controller = new AppUpdateNotificationController(
            Mock.Of<ILogger<AppUpdateNotificationController>>(),
            CreateUserManager(userId.ToString()).Object,
            service.Object,
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>()
        )
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity()),
                },
            },
        };
        (await controller.Check(new AppUpdateNotificationRequest("  "), CancellationToken.None))
            .Should()
            .BeOfType<BadRequestResult>();
        (
            await controller.Check(
                new AppUpdateNotificationRequest(new string('x', 129)),
                CancellationToken.None
            )
        )
            .Should()
            .BeOfType<BadRequestResult>();
        (
            await controller.Check(
                new AppUpdateNotificationRequest(" v3.0.0 "),
                CancellationToken.None
            )
        )
            .Should()
            .BeOfType<NoContentResult>();
        service.Verify(
            s => s.CheckAsync(userId, "v3.0.0", It.IsAny<CancellationToken>()),
            Times.Once
        );

        var unauthorized = new AppUpdateNotificationController(
            Mock.Of<ILogger<AppUpdateNotificationController>>(),
            CreateUserManager(null).Object,
            service.Object,
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>()
        )
        {
            ControllerContext = controller.ControllerContext,
        };
        (
            await unauthorized.Check(
                new AppUpdateNotificationRequest("v3.0.0"),
                CancellationToken.None
            )
        )
            .Should()
            .BeOfType<UnauthorizedResult>();
        service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MarkRead_UsesAuthenticatedUserAndRejectsInvalidBatches()
    {
        var userId = Guid.NewGuid();
        var service = new Mock<IInboxNotificationService>();
        var controller = CreateController(userId.ToString(), service);
        var id = Guid.NewGuid();

        (await controller.MarkRead(new InboxReadRequest([id]), CancellationToken.None))
            .Should()
            .BeOfType<NoContentResult>();
        service.Verify(
            item =>
                item.MarkReadAsync(
                    userId,
                    It.Is<Guid[]>(ids => ids[0] == id),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        (await controller.MarkRead(new InboxReadRequest([]), CancellationToken.None))
            .Should()
            .BeOfType<BadRequestResult>();
        (await controller.MarkRead(new InboxReadRequest(new Guid[101]), CancellationToken.None))
            .Should()
            .BeOfType<BadRequestResult>();
    }

    [Fact]
    public async Task ReadAndPreferences_RejectMissingIdentityAndInvalidInput()
    {
        var service = new Mock<IInboxNotificationService>();
        var unauthorized = CreateController(null, service);
        (await unauthorized.Read(null, null, CancellationToken.None))
            .Should()
            .BeOfType<UnauthorizedResult>();

        var controller = CreateController(Guid.NewGuid().ToString(), service);
        (await controller.Read(DateTimeOffset.UtcNow, null, CancellationToken.None))
            .Should()
            .BeOfType<BadRequestResult>();
        (
            await controller.SetPreferences(
                new InboxPreferencesRequest(["not_supported"]),
                CancellationToken.None
            )
        )
            .Should()
            .BeOfType<BadRequestResult>();
        (
            await controller.SetPreferences(
                new InboxPreferencesRequest(["sync_failed", "sync_failed"]),
                CancellationToken.None
            )
        )
            .Should()
            .BeOfType<BadRequestResult>();
        service.Verify(
            item =>
                item.SetPreferencesAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string[]>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    private static InboxNotificationController CreateController(
        string? userId,
        Mock<IInboxNotificationService> service
    )
    {
        var userManager = CreateUserManager(userId);
        return new InboxNotificationController(
            Mock.Of<ILogger<InboxNotificationController>>(),
            userManager.Object,
            service.Object,
            new InboxNotificationBroadcaster(),
            Mock.Of<IDatabaseOperationCoordinator>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>()
        )
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity()),
                },
            },
        };
    }

    private static Mock<UserManager<ApplicationUser>> CreateUserManager(string? userId)
    {
        var userManager = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(),
            Options.Create(new IdentityOptions()),
            Mock.Of<IPasswordHasher<ApplicationUser>>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            Mock.Of<ILookupNormalizer>(),
            new IdentityErrorDescriber(),
            Mock.Of<IServiceProvider>(),
            Mock.Of<ILogger<UserManager<ApplicationUser>>>()
        );
        userManager
            .Setup(manager => manager.GetUserId(It.IsAny<ClaimsPrincipal>()))
            .Returns(userId);
        return userManager;
    }
}
