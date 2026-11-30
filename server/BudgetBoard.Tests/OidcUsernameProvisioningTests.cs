using System.Security.Claims;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Utils;
using BudgetBoard.WebAPI.Overrides;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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
        await using var dbContext = CreateUserDataContext();
        var service = CreateService(userManager.Object, dbContext);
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
        UserManager<ApplicationUser> userManager,
        UserDataContext dbContext
    ) =>
        new(
            userManager,
            dbContext,
            new ConfigurationBuilder().Build(),
            Mock.Of<IWidgetSettingsService>(),
            Mock.Of<ISuperuserService>(),
            DataProtectionProvider.Create("OidcUsernameProvisioningTests"),
            NullLogger<ExternalUserProvisioningService>.Instance,
            TestHelper.CreateMockLocalizer<ApiLogStrings>()
        );

    private static UserDataContext CreateUserDataContext()
    {
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var dbContext = new UserDataContext(options);
        dbContext.Database.EnsureCreated();
        return dbContext;
    }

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

    [Fact]
    public async Task CompleteExternalUserProvisioningAsync_WhenUsernameContainsDisallowedCharacters_ReturnsValidationError()
    {
        var userManager = CreateUserManager();
        userManager
            .Setup(manager =>
                manager.FindByLoginAsync(
                    IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider,
                    "provider-user-id"
                )
            )
            .ReturnsAsync((ApplicationUser?)null);
        await using var dbContext = CreateUserDataContext();
        var service = CreateService(userManager.Object, dbContext);
        var principal = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim("sub", "provider-user-id")], "oidc")
        );

        var handoff = await service.ProvisionExternalUserAsync(
            principal,
            new DefaultHttpContext(),
            IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
        );

        var result = await service.CompleteExternalUserProvisioningAsync(
            handoff.ProvisioningToken!,
            "invalid username",
            null,
            new DefaultHttpContext()
        );

        result.ErrorCode.Should().Be("InvalidUsername");
        userManager.Verify(
            manager => manager.CreateAsync(It.IsAny<ApplicationUser>()),
            Times.Never
        );
    }

    [Fact]
    public async Task CompleteExternalUserProvisioningAsync_CreatesAndSignsInUserWithUnconfirmedRecoveryEmail()
    {
        var builder = WebApplication.CreateBuilder();
        var widgetSettingsService = new Mock<IWidgetSettingsService>();
        widgetSettingsService
            .Setup(service =>
                service.CreateWidgetSettingsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IWidgetSettingsCreateRequest>()
                )
            )
            .Returns(Task.CompletedTask);
        builder.Services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString())
        );
        builder.Services.AddDataProtection();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IWidgetSettingsService>(widgetSettingsService.Object);
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder
            .Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<UserDataContext>();
        builder.Services.AddScoped<ISuperuserService, SuperuserService>();

        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var superuserService = scope.ServiceProvider.GetRequiredService<ISuperuserService>();
        await superuserService.EnsureRoleAsync();

        var service = new ExternalUserProvisioningService(
            userManager,
            scope.ServiceProvider.GetRequiredService<UserDataContext>(),
            app.Configuration,
            widgetSettingsService.Object,
            superuserService,
            DataProtectionProvider.Create("OidcUsernameProvisioningSuccessTests"),
            NullLogger<ExternalUserProvisioningService>.Instance,
            TestHelper.CreateMockLocalizer<ApiLogStrings>()
        );
        var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(
                [
                    new Claim("sub", "provider-user-id"),
                    new Claim("email", "provider@example.com"),
                    new Claim("email_verified", "false"),
                ],
                "oidc"
            )
        );

        var handoff = await service.ProvisionExternalUserAsync(
            principal,
            httpContext,
            IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
        );
        var concurrentHandoff = await service.ProvisionExternalUserAsync(
            principal,
            httpContext,
            IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
        );

        var result = await service.CompleteExternalUserProvisioningAsync(
            handoff.ProvisioningToken!,
            "oidc-user",
            "recovery@example.com",
            httpContext
        );

        result.Succeeded.Should().BeTrue();
        result.EmailConfirmationRequired.Should().BeTrue();
        var replayResult = await service.CompleteExternalUserProvisioningAsync(
            handoff.ProvisioningToken!,
            "oidc-user",
            "recovery@example.com",
            httpContext
        );
        replayResult.Succeeded.Should().BeFalse();

        var concurrentResult = await service.CompleteExternalUserProvisioningAsync(
            concurrentHandoff.ProvisioningToken!,
            "oidc-user",
            "recovery@example.com",
            httpContext
        );
        concurrentResult.Succeeded.Should().BeTrue();

        var concurrentReplayResult = await service.CompleteExternalUserProvisioningAsync(
            concurrentHandoff.ProvisioningToken!,
            "oidc-user",
            "recovery@example.com",
            httpContext
        );
        concurrentReplayResult.Succeeded.Should().BeFalse();
        var user = await userManager.FindByNameAsync("oidc-user");
        user.Should().NotBeNull();
        user!.Email.Should().Be("recovery@example.com");
        user.EmailConfirmed.Should().BeFalse();
        var logins = await userManager.GetLoginsAsync(user);
        logins.Should().ContainSingle(login =>
            login.LoginProvider == IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
            && login.ProviderKey == "provider-user-id"
        );
        httpContext.Response.Headers.Should().ContainKey("Set-Cookie");
    }
}
