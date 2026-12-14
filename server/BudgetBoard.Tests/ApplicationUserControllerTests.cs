using System.Security.Claims;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.WebAPI.Controllers;
using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class ApplicationUserControllerTests
{
    [Fact]
    public void ReadRecoveryState_UsesOnlySignedInClaims()
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "superuser" };
        var userManager = CreateMockUserManager(user);
        var signInManager = CreateMockSignInManager(userManager.Object, user);
        var applicationUserService = new Mock<IApplicationUserService>();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                        new Claim(ClaimTypes.Name, "superuser"),
                        new Claim(ClaimTypes.Role, SuperuserConstants.RoleName),
                    ],
                    "test"
                )
            ),
        };
        DatabaseMaintenanceRecoveryRequest.Mark(context);
        var controller = new ApplicationUserController(
            Mock.Of<ILogger<ApplicationUserController>>(),
            userManager.Object,
            signInManager.Object,
            applicationUserService.Object,
            Mock.Of<IOidcTokenService>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>()
        )
        {
            ControllerContext = new ControllerContext { HttpContext = context },
        };

        var result = controller.ReadRecoveryState();

        var response = result.Should().BeOfType<OkObjectResult>().Subject.Value;
        response.Should()
            .BeEquivalentTo(
                new ApplicationUserRecoveryStateResponse(user.Id, user.UserName, true)
            );
        applicationUserService.Verify(
            service =>
                service.ReadApplicationUserAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<UserManager<ApplicationUser>>()
                ),
            Times.Never
        );
        userManager.Verify(
            manager => manager.GetUserId(It.IsAny<ClaimsPrincipal>()),
            Times.Never
        );
    }

    [Fact]
    public async Task DisconnectOidcLogin_RefreshesCurrentSignIn()
    {
        var user = new ApplicationUser { Id = Guid.NewGuid() };
        var userManager = CreateMockUserManager(user);
        var signInManager = CreateMockSignInManager(userManager.Object, user);
        var applicationUserService = new Mock<IApplicationUserService>();
        applicationUserService
            .Setup(service =>
                service.DisconnectOidcLoginAsync(user.Id, userManager.Object)
            )
            .Returns(Task.CompletedTask);

        var controller = new ApplicationUserController(
            Mock.Of<ILogger<ApplicationUserController>>(),
            userManager.Object,
            signInManager.Object,
            applicationUserService.Object,
            Mock.Of<IOidcTokenService>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>()
        )
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(
                        new ClaimsIdentity(
                            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())],
                            "test"
                        )
                    ),
                },
            },
        };

        var result = await controller.DisconnectOidcLogin();

        result.Should().BeOfType<OkResult>();
        signInManager.Verify(manager => manager.RefreshSignInAsync(user), Times.Once);
    }

    private static Mock<UserManager<ApplicationUser>> CreateMockUserManager(
        ApplicationUser user
    )
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        var userManager = new Mock<UserManager<ApplicationUser>>(
            store.Object,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!
        );

        userManager
            .Setup(manager => manager.GetUserId(It.IsAny<ClaimsPrincipal>()))
            .Returns(user.Id.ToString());
        userManager
            .Setup(manager => manager.FindByIdAsync(user.Id.ToString()))
            .ReturnsAsync(user);

        return userManager;
    }

    private static Mock<SignInManager<ApplicationUser>> CreateMockSignInManager(
        UserManager<ApplicationUser> userManager,
        ApplicationUser user
    )
    {
        var signInManager = new Mock<SignInManager<ApplicationUser>>(
            userManager,
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IUserClaimsPrincipalFactory<ApplicationUser>>(),
            Options.Create(new IdentityOptions()),
            Mock.Of<ILogger<SignInManager<ApplicationUser>>>(),
            Mock.Of<IAuthenticationSchemeProvider>(),
            Mock.Of<IUserConfirmation<ApplicationUser>>()
        );

        signInManager
            .Setup(manager => manager.RefreshSignInAsync(user))
            .Returns(Task.CompletedTask);

        return signInManager;
    }
}
