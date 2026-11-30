using System.Collections.Concurrent;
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

    private static UserDataContext CreateUserDataContext(string? databaseName = null)
    {
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString())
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
    public async Task CompleteExternalUserProvisioningAsync_WhenRollbackDeleteFails_Throws()
    {
        var providerKey = "provider-user-id";
        var existingUser = new ApplicationUser { UserName = "already-linked" };
        var userManager = CreateUserManager();
        userManager
            .SetupSequence(manager =>
                manager.FindByLoginAsync(
                    IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider,
                    providerKey
                )
            )
            .ReturnsAsync((ApplicationUser?)null)
            .ReturnsAsync((ApplicationUser?)null)
            .ReturnsAsync(existingUser);
        userManager
            .Setup(manager => manager.CreateAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Success);
        userManager
            .Setup(manager =>
                manager.AddLoginAsync(
                    It.IsAny<ApplicationUser>(),
                    It.IsAny<UserLoginInfo>()
                )
            )
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Code = "LoginAddFailed" }));
        userManager
            .Setup(manager => manager.DeleteAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Code = "DeleteFailed" }));

        await using var dbContext = CreateUserDataContext();
        var widgetSettingsService = new Mock<IWidgetSettingsService>();
        widgetSettingsService
            .Setup(service =>
                service.CreateWidgetSettingsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IWidgetSettingsCreateRequest>()
                )
            )
            .Returns(Task.CompletedTask);
        var superuserService = new SuperuserService(
            null!,
            null!,
            dbContext,
            null!,
            null!,
            null!,
            NullLogger<SuperuserService>.Instance,
            null!,
            null!
        );
        var service = new ExternalUserProvisioningService(
            userManager.Object,
            dbContext,
            new ConfigurationBuilder().Build(),
            widgetSettingsService.Object,
            superuserService,
            DataProtectionProvider.Create("OidcProvisioningRollbackFailureTests"),
            NullLogger<ExternalUserProvisioningService>.Instance,
            TestHelper.CreateMockLocalizer<ApiLogStrings>()
        );
        var httpContext = new DefaultHttpContext();
        var principal = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim("sub", providerKey)], "oidc")
        );

        var handoff = await service.ProvisionExternalUserAsync(
            principal,
            httpContext,
            IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
        );

        var completion = () =>
            service.CompleteExternalUserProvisioningAsync(
                handoff.ProvisioningToken!,
                "new-user",
                null,
                httpContext
            );

        await completion.Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage("Failed to roll back partially provisioned OIDC user.");
        userManager.Verify(manager => manager.DeleteAsync(It.IsAny<ApplicationUser>()), Times.Once);
        (await dbContext.ConsumedExternalProvisioningNonces.ToListAsync()).Should().BeEmpty();
        httpContext.Response.Headers.Should().NotContainKey("Set-Cookie");
    }

    [Fact]
    public async Task CompleteExternalUserProvisioningAsync_WhenTwoRequestsRaceToAddSameLogin_ConsumesBothNonces()
    {
        const string providerKey = "provider-user-id";
        var loginLookupCount = 0;
        var addLoginCount = 0;
        ApplicationUser? linkedUser = null;
        var firstLoginLookupsComplete = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var createdUsers = new ConcurrentBag<ApplicationUser>();
        var deletedUsers = new ConcurrentBag<ApplicationUser>();
        var addedLogins = new ConcurrentBag<(ApplicationUser User, UserLoginInfo Login)>();
        var userManager = CreateUserManager();
        userManager
            .Setup(manager =>
                manager.FindByLoginAsync(
                    IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider,
                    providerKey
                )
            )
            .Returns(async () =>
            {
                var lookupNumber = Interlocked.Increment(ref loginLookupCount);
                if (lookupNumber <= 2)
                {
                    return null;
                }

                if (lookupNumber <= 4)
                {
                    if (lookupNumber == 4)
                    {
                        firstLoginLookupsComplete.TrySetResult(true);
                    }

                    await firstLoginLookupsComplete.Task.WaitAsync(TimeSpan.FromSeconds(10));
                    return null;
                }

                return Volatile.Read(ref linkedUser);
            });
        userManager
            .Setup(manager => manager.CreateAsync(It.IsAny<ApplicationUser>()))
            .Returns<ApplicationUser>(user =>
            {
                createdUsers.Add(user);
                return Task.FromResult(IdentityResult.Success);
            });
        userManager
            .Setup(manager =>
                manager.AddLoginAsync(
                    It.IsAny<ApplicationUser>(),
                    It.IsAny<UserLoginInfo>()
                )
            )
            .Returns<ApplicationUser, UserLoginInfo>(
                (user, login) =>
                {
                    if (Interlocked.Increment(ref addLoginCount) == 1)
                    {
                        Volatile.Write(ref linkedUser, user);
                        addedLogins.Add((user, login));
                        return Task.FromResult(IdentityResult.Success);
                    }

                    return Task.FromResult(
                        IdentityResult.Failed(new IdentityError { Code = "LoginAddFailed" })
                    );
                }
            );
        userManager
            .Setup(manager => manager.DeleteAsync(It.IsAny<ApplicationUser>()))
            .Returns<ApplicationUser>(user =>
            {
                deletedUsers.Add(user);
                return Task.FromResult(IdentityResult.Success);
            });
        userManager
            .Setup(manager => manager.GetSecurityStampAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(string.Empty);
        userManager
            .Setup(manager => manager.GetRolesAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(new List<string>());
        userManager
            .Setup(manager => manager.GetUsersInRoleAsync(It.IsAny<string>()))
            .ReturnsAsync(new List<ApplicationUser>
            {
                new() { UserName = "existing-superuser" },
            });

        var databaseName = Guid.NewGuid().ToString();
        await using var firstDbContext = CreateUserDataContext(databaseName);
        await using var secondDbContext = CreateUserDataContext(databaseName);
        var widgetSettingsService = new Mock<IWidgetSettingsService>();
        widgetSettingsService
            .Setup(service =>
                service.CreateWidgetSettingsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IWidgetSettingsCreateRequest>()
                )
            )
            .Returns(Task.CompletedTask);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddDataProtection();
        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme);
        await using var app = builder.Build();
        var firstHttpContext = new DefaultHttpContext { RequestServices = app.Services };
        var secondHttpContext = new DefaultHttpContext { RequestServices = app.Services };
        var dataProtectionProvider = DataProtectionProvider.Create(
            "OidcProvisioningConcurrentLoginTests"
        );

        ExternalUserProvisioningService CreateService(UserDataContext dbContext) =>
            new(
                userManager.Object,
                dbContext,
                app.Configuration,
                widgetSettingsService.Object,
                new SuperuserService(
                    userManager.Object,
                    null!,
                    dbContext,
                    null!,
                    null!,
                    null!,
                    NullLogger<SuperuserService>.Instance,
                    null!,
                    null!
                ),
                dataProtectionProvider,
                NullLogger<ExternalUserProvisioningService>.Instance,
                TestHelper.CreateMockLocalizer<ApiLogStrings>()
            );

        var firstService = CreateService(firstDbContext);
        var secondService = CreateService(secondDbContext);
        var principal = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim("sub", providerKey)], "oidc")
        );

        var firstHandoff = await firstService.ProvisionExternalUserAsync(
            principal,
            firstHttpContext,
            IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
        );
        var secondHandoff = await secondService.ProvisionExternalUserAsync(
            principal,
            secondHttpContext,
            IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
        );

        var firstCompletion = firstService.CompleteExternalUserProvisioningAsync(
            firstHandoff.ProvisioningToken!,
            "new-user",
            null,
            firstHttpContext
        );
        var secondCompletion = secondService.CompleteExternalUserProvisioningAsync(
            secondHandoff.ProvisioningToken!,
            "new-user",
            null,
            secondHttpContext
        );
        var results = await Task.WhenAll(firstCompletion, secondCompletion);

        results.Should().OnlyContain(result => result.Succeeded);
        createdUsers.Should().HaveCount(2);
        deletedUsers.Should().ContainSingle();
        var persistedUsers = createdUsers.Except(deletedUsers).ToArray();
        persistedUsers.Should().ContainSingle();
        persistedUsers[0].Should().BeSameAs(Volatile.Read(ref linkedUser));
        addedLogins.Should().ContainSingle(login =>
            login.User == persistedUsers[0]
            && login.Login.LoginProvider
                == IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
            && login.Login.ProviderKey == providerKey
        );
        userManager.Verify(manager => manager.DeleteAsync(It.IsAny<ApplicationUser>()), Times.Once);
        (await firstDbContext.ConsumedExternalProvisioningNonces.ToListAsync()).Should().HaveCount(2);

        var firstReplay = await firstService.CompleteExternalUserProvisioningAsync(
            firstHandoff.ProvisioningToken!,
            "new-user",
            null,
            firstHttpContext
        );
        var secondReplay = await secondService.CompleteExternalUserProvisioningAsync(
            secondHandoff.ProvisioningToken!,
            "new-user",
            null,
            secondHttpContext
        );
        firstReplay.Succeeded.Should().BeFalse();
        secondReplay.Succeeded.Should().BeFalse();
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

        var freshSignInResult = await service.ProvisionExternalUserAsync(
            principal,
            httpContext,
            IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
        );
        freshSignInResult.Succeeded.Should().BeTrue();
        freshSignInResult.RequiresUsername.Should().BeFalse();
        freshSignInResult.ProvisioningToken.Should().BeNull();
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
