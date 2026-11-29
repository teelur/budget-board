using System.Security.Claims;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Utils;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class OidcUsernameProvisioningTests
{
    [Fact]
    public async Task ProvisionExternalUserAsync_WhenSubjectHasNoEmail_RequiresUsernameWithoutRecoveryEmail()
    {
        var userManager = CreateUserManager();
        var service = CreateService(userManager.Object);
        var principal = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim("sub", "provider-user-id")], "oidc")
        );

        var result = await service.ProvisionExternalUserAsync(
            principal,
            new DefaultHttpContext(),
            "oidc"
        );

        result.RequiresUsername.Should().BeTrue();
        result.ProvisioningToken.Should().NotBeNullOrWhiteSpace();
        result.SuggestedRecoveryEmail.Should().BeNull();
        userManager.Verify(
            manager => manager.FindByLoginAsync("oidc", "provider-user-id"),
            Times.Once
        );
        userManager.Verify(manager => manager.FindByEmailAsync(It.IsAny<string>()), Times.Never);
    }

    private static ExternalUserProvisioningService CreateService(
        UserManager<ApplicationUser> userManager
    ) =>
        new(
            userManager,
            new ConfigurationBuilder().Build(),
            Mock.Of<IWidgetSettingsService>(),
            Mock.Of<ISuperuserService>(),
            DataProtectionProvider.Create("OidcUsernameProvisioningTests"),
            NullLogger<ExternalUserProvisioningService>.Instance,
            TestHelper.CreateMockLocalizer<ApiLogStrings>()
        );

    private static Mock<UserManager<ApplicationUser>> CreateUserManager()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(
            store.Object,
            Options.Create(new IdentityOptions()),
            Mock.Of<IPasswordHasher<ApplicationUser>>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            Mock.Of<ILookupNormalizer>(),
            new IdentityErrorDescriber(),
            Mock.Of<IServiceProvider>(),
            NullLogger<UserManager<ApplicationUser>>.Instance
        );
    }
}
