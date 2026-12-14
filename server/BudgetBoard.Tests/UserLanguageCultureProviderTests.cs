using System.Security.Claims;
using BudgetBoard.Database.Models;
using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Utils;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class UserLanguageCultureProviderTests
{
    [Fact]
    public async Task DetermineProviderCultureResult_SkipsUserLookupForMaintenanceRecovery()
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
            NullLogger<UserManager<ApplicationUser>>.Instance
        );
        var services = new ServiceCollection();
        services.AddSingleton(userManager.Object);
        using var provider = services.BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = provider };
        context.User = new ClaimsPrincipal(
            new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
                "test"
            )
        );
        DatabaseMaintenanceRecoveryRequest.Mark(context);

        var result = await new UserLanguageCultureProvider().DetermineProviderCultureResult(context);

        result.Should().BeNull();
        userManager.Verify(
            manager => manager.GetUserId(It.IsAny<ClaimsPrincipal>()),
            Times.Never
        );
    }
}
