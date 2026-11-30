using System.Security.Claims;
using BudgetBoard.Database.Models;
using BudgetBoard.WebAPI.Controllers;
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

public sealed class SuperuserControllerTests
{
    [Fact]
    public async Task UpdateUsername_WhenActorRenamesSelf_RefreshesCurrentSignIn()
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "owner" };
        var userManager = CreateMockUserManager(user);
        var signInManager = CreateMockSignInManager(userManager.Object, user);
        var superuserService = new Mock<ISuperuserService>();
        superuserService
            .Setup(service =>
                service.UpdateUsernameAsync(
                    user.Id,
                    It.IsAny<UpdateManagedUserUsernameRequest>(),
                    user.Id,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                SuperuserOperationResult.Success(
                    new ManagedUserResponse(
                        user.Id,
                        "renamed-owner",
                        null,
                        true,
                        false,
                        false,
                        false,
                        true
                    )
                )
            );

        var controller = new SuperuserController(
            superuserService.Object,
            userManager.Object,
            signInManager.Object,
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

        var result = await controller.UpdateUsername(
            user.Id,
            new UpdateManagedUserUsernameRequest { Username = "renamed-owner" },
            CancellationToken.None
        );

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(200);
        signInManager.Verify(manager => manager.RefreshSignInAsync(user), Times.Once);
    }

    private static Mock<UserManager<ApplicationUser>> CreateMockUserManager(
        ApplicationUser user
    )
    {
        var userManager = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(),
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
