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

public class NotificationDestinationControllerTests
{
    [Fact]
    public async Task Create_ValidationFailure_ReturnsValidationMessage()
    {
        const string validationMessage = "The Discord webhook URL is invalid.";
        var service = new Mock<INotificationDestinationService>();
        service
            .Setup(currentService =>
                currentService.CreateAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<NotificationDestinationRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new ArgumentException(validationMessage));
        var controller = CreateController(service);

        var result = await controller.Create(
            new NotificationDestinationRequest { Name = "Discord", EventTypes = [] },
            CancellationToken.None
        );

        result.Should().BeOfType<BadRequestObjectResult>().Which.Value.Should().Be(validationMessage);
    }

    [Fact]
    public async Task Create_UnexpectedConfigurationFailure_ReturnsGenericMessage()
    {
        var service = new Mock<INotificationDestinationService>();
        service
            .Setup(currentService =>
                currentService.CreateAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<NotificationDestinationRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("Internal configuration detail."));
        var controller = CreateController(service);

        var result = await controller.Create(
            new NotificationDestinationRequest { Name = "Discord", EventTypes = [] },
            CancellationToken.None
        );

        result
            .Should()
            .BeOfType<ObjectResult>()
            .Which
            .Should()
            .Match<ObjectResult>(response =>
                response.StatusCode == StatusCodes.Status500InternalServerError
                && Equals(response.Value, "NotificationInvalidConfiguration")
            );
    }

    private static NotificationDestinationController CreateController(
        Mock<INotificationDestinationService> service
    )
    {
        var userId = Guid.NewGuid();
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
            .Returns(userId.ToString());

        return new NotificationDestinationController(
            Mock.Of<ILogger<NotificationDestinationController>>(),
            userManager.Object,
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
    }
}
