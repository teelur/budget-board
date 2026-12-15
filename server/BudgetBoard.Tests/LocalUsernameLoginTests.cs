using System.Net;
using System.Security.Claims;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Overrides;
using BudgetBoard.WebAPI.Extensions;
using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class LocalUsernameLoginTests
{
    [Fact]
    public async Task Register_ReturnsCreatedAccountWhenConfirmationEmailFails()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["EMAIL_SENDER"] = "sender@example.com";
        builder.Configuration["EMAIL_SMTP_HOST"] = "smtp.example.com";

        var databaseName = Guid.NewGuid().ToString();
        var emailSender = new Mock<IEmailSender<ApplicationUser>>();
        emailSender
            .Setup(sender =>
                sender.SendConfirmationLinkAsync(
                    It.IsAny<ApplicationUser>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("SMTP unavailable"));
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
            options.UseInMemoryDatabase(databaseName)
        );
        builder.Services.AddDataProtection();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddAuthorization();
        builder.Services.AddBudgetBoardAuthentication();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IEmailSender<ApplicationUser>>(emailSender.Object);
        builder.Services.AddSingleton<IWidgetSettingsService>(widgetSettingsService.Object);
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());
        builder
            .Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<UserDataContext>()
            .AddApiEndpoints();
        builder.Services.AddScoped<ISuperuserService, SuperuserService>();

        await using var app = builder.Build();
        app.MyMapIdentityApi<ApplicationUser>(
            new IdentityApiEndpointRouteBuilderOptions
            {
                ExcludeForgotPasswordPost = true,
                ExcludeResetPasswordPost = true,
            }
        );
        app.UseAuthentication();
        app.UseAuthorization();
        app.Urls.Add("http://127.0.0.1:0");

        using (var scope = app.Services.CreateScope())
        {
            var superuserService = scope.ServiceProvider.GetRequiredService<ISuperuserService>();
            await superuserService.EnsureRoleAsync();
        }

        await app.StartAsync();
        var server = app.Services.GetRequiredService<IServer>();
        var serverAddress = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(serverAddress) };

        var response = await client.PostAsJsonAsync(
            "/api/register",
            new
            {
                username = "local-user",
                email = "local-user@example.com",
                password = "Password1!",
            }
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var registrationResponse = await response.Content.ReadFromJsonAsync<RegisterResponse>();
        registrationResponse.Should().NotBeNull();
        registrationResponse!.EmailConfirmationRequired.Should().BeTrue();
        registrationResponse.EmailConfirmationSent.Should().BeFalse();
        emailSender.Verify(
            sender =>
                sender.SendConfirmationLinkAsync(
                    It.IsAny<ApplicationUser>(),
                    "local-user@example.com",
                    It.IsAny<string>()
                ),
            Times.Once
        );

        using var resultScope = app.Services.CreateScope();
        var userManager = resultScope.ServiceProvider.GetRequiredService<
            UserManager<ApplicationUser>
        >();
        (await userManager.FindByNameAsync("local-user")).Should().NotBeNull();
    }

    [Fact]
    public async Task Register_WaitsForSlowConfirmationEmailBeforeReturning()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["EMAIL_SENDER"] = "sender@example.com";
        builder.Configuration["EMAIL_SMTP_HOST"] = "smtp.example.com";
        var databaseName = Guid.NewGuid().ToString();

        var sendStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var finishSend = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var emailSender = new Mock<IEmailSender<ApplicationUser>>();
        emailSender
            .Setup(sender =>
                sender.SendConfirmationLinkAsync(
                    It.IsAny<ApplicationUser>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                )
            )
            .Returns((ApplicationUser user, string email, string link) =>
            {
                sendStarted.TrySetResult(true);
                return finishSend.Task;
            });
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
            options.UseInMemoryDatabase(databaseName)
        );
        builder.Services.AddDataProtection();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddAuthorization();
        builder.Services.AddBudgetBoardAuthentication();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IEmailSender<ApplicationUser>>(emailSender.Object);
        builder.Services.AddSingleton<IWidgetSettingsService>(widgetSettingsService.Object);
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());
        builder
            .Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<UserDataContext>()
            .AddApiEndpoints();
        builder.Services.AddScoped<ISuperuserService, SuperuserService>();

        await using var app = builder.Build();
        app.MyMapIdentityApi<ApplicationUser>(
            new IdentityApiEndpointRouteBuilderOptions
            {
                ExcludeForgotPasswordPost = true,
                ExcludeResetPasswordPost = true,
            }
        );
        app.UseAuthentication();
        app.UseAuthorization();
        app.Urls.Add("http://127.0.0.1:0");

        using (var scope = app.Services.CreateScope())
        {
            var superuserService = scope.ServiceProvider.GetRequiredService<ISuperuserService>();
            await superuserService.EnsureRoleAsync();
        }

        await app.StartAsync();
        var server = app.Services.GetRequiredService<IServer>();
        var serverAddress = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(serverAddress) };

        var registrationTask = client.PostAsJsonAsync(
            "/api/register",
            new
            {
                username = "slow-email-user",
                email = "slow-email-user@example.com",
                password = "Password1!",
            }
        );
        await sendStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(TimeSpan.FromMilliseconds(3200));
        registrationTask.IsCompleted.Should().BeFalse();

        finishSend.TrySetResult(true);
        var response = await registrationTask.WaitAsync(TimeSpan.FromSeconds(5));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var registrationResponse = await response.Content.ReadFromJsonAsync<RegisterResponse>();
        registrationResponse.Should().NotBeNull();
        registrationResponse!.EmailConfirmationSent.Should().BeTrue();
        emailSender.Verify(
            sender =>
                sender.SendConfirmationLinkAsync(
                    It.IsAny<ApplicationUser>(),
                    "slow-email-user@example.com",
                    It.IsAny<string>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task CreatingPasswordForOidcUser_KeepsTheUserAuthenticated()
    {
        var builder = WebApplication.CreateBuilder();
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(databaseName)
        );
        builder.Services.AddDataProtection();
        builder.Services.AddAuthorization();
        builder.Services.AddBudgetBoardAuthentication();
        builder
            .Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 3;
                options.Password.RequiredUniqueChars = 0;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireDigit = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.SignIn.RequireConfirmedAccount = false;
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddEntityFrameworkStores<UserDataContext>()
            .AddApiEndpoints();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(Mock.Of<IEmailSender<ApplicationUser>>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());

        await using var app = builder.Build();
        app.MyMapIdentityApi<ApplicationUser>(
            new IdentityApiEndpointRouteBuilderOptions
            {
                ExcludeForgotPasswordPost = true,
                ExcludeResetPasswordPost = true,
            }
        );
        app.MapGet(
            "/test/sign-in",
            async (HttpContext context, UserManager<ApplicationUser> userManager) =>
            {
                var user = await userManager.FindByNameAsync("oidc-user");
                var claims = new List<Claim>
                {
                    new(ClaimTypes.NameIdentifier, user!.Id.ToString()),
                    new(ClaimTypes.Name, user.UserName!),
                    new(
                        new IdentityOptions().ClaimsIdentity.SecurityStampClaimType,
                        await userManager.GetSecurityStampAsync(user)
                    ),
                };
                var identity = new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme);
                await context.SignInAsync(
                    IdentityConstants.ApplicationScheme,
                    new ClaimsPrincipal(identity),
                    new AuthenticationProperties { IsPersistent = true }
                );
                return TypedResults.Ok();
            }
        );
        app.UseAuthentication();
        app.UseAuthorization();
        app.Urls.Add("http://127.0.0.1:0");

        using (var scope = app.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "oidc-user" };
            (await userManager.CreateAsync(user)).Succeeded.Should().BeTrue();
            (
                await userManager.AddLoginAsync(
                    user,
                    new UserLoginInfo("oidc-provider", "oidc-subject", "OIDC")
                )
            ).Succeeded.Should().BeTrue();
        }

        await app.StartAsync();
        var server = app.Services.GetRequiredService<IServer>();
        var serverAddress = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var cookieContainer = new CookieContainer();
        using var handler = new HttpClientHandler { CookieContainer = cookieContainer };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(serverAddress) };

        (await client.GetAsync("/test/sign-in")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/manage/info")).StatusCode.Should().Be(HttpStatusCode.OK);

        var setPasswordResponse = await client.PostAsJsonAsync(
            "/api/manage/info",
            new { newPassword = "new-password" }
        );
        setPasswordResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        (await client.GetAsync("/api/manage/info"))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ChangingPasswordForUnconfirmedUser_KeepsTheUserAuthenticated()
    {
        var builder = WebApplication.CreateBuilder();
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(databaseName)
        );
        builder.Services.AddDataProtection();
        builder.Services.AddAuthorization();
        builder.Services.AddBudgetBoardAuthentication();
        builder
            .Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 3;
                options.Password.RequiredUniqueChars = 0;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireDigit = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.SignIn.RequireConfirmedAccount = false;
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddEntityFrameworkStores<UserDataContext>()
            .AddApiEndpoints();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(Mock.Of<IEmailSender<ApplicationUser>>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());

        await using var app = builder.Build();
        app.MyMapIdentityApi<ApplicationUser>(
            new IdentityApiEndpointRouteBuilderOptions
            {
                ExcludeForgotPasswordPost = true,
                ExcludeResetPasswordPost = true,
            }
        );
        app.UseAuthentication();
        app.UseAuthorization();
        app.Urls.Add("http://127.0.0.1:0");

        using var scope = app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = "local-user",
            Email = "local-user@example.com",
            EmailConfirmed = false,
        };
        (await userManager.CreateAsync(user, "password")).Succeeded.Should().BeTrue();
        var storedUser = await userManager.FindByNameAsync("local-user");
        storedUser.Should().NotBeNull();
        (await userManager.CheckPasswordAsync(storedUser!, "password")).Should().BeTrue();

        await app.StartAsync();
        var isAuthenticatedEndpoint = ((IEndpointRouteBuilder)app)
            .DataSources.SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(endpoint => endpoint.RoutePattern.RawText == "/api/isAuthenticated");
        isAuthenticatedEndpoint.Metadata
            .GetMetadata<AllowDuringDatabaseMaintenanceAttribute>()
            .Should()
            .NotBeNull();
        isAuthenticatedEndpoint.Metadata
            .GetMetadata<BypassDatabaseOperationLockDuringMaintenanceAttribute>()
            .Should()
            .NotBeNull();

        var server = app.Services.GetRequiredService<IServer>();
        var serverAddress = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(serverAddress) };

        var authenticationStatus = await client.GetFromJsonAsync<IsAuthenticatedResponse>(
            "/api/isAuthenticated"
        );
        authenticationStatus!.EmailRecoveryEnabled.Should().BeFalse();

        var emailLogin = await client.PostAsJsonAsync(
            "/api/login",
            new { username = "local-user@example.com", password = "password" }
        );
        emailLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var usernameLogin = await client.PostAsJsonAsync(
            "/api/login",
            new { username = "local-user", password = "password" }
        );
        usernameLogin
            .StatusCode.Should()
            .Be(
                HttpStatusCode.OK,
                "response body was {0}",
                await usernameLogin.Content.ReadAsStringAsync()
            );

        var passwordChangeResponse = await client.PostAsJsonAsync(
            "/api/manage/info",
            new { oldPassword = "password", newPassword = "updated-password" }
        );
        passwordChangeResponse
            .StatusCode.Should()
            .Be(
                HttpStatusCode.OK,
                "response body was {0}",
                await passwordChangeResponse.Content.ReadAsStringAsync()
            );
        (await client.GetAsync("/api/manage/info")).StatusCode.Should().Be(HttpStatusCode.OK);

        using var verificationScope = app.Services.CreateScope();
        var verificationUserManager =
            verificationScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var updatedUser = await verificationUserManager.FindByNameAsync("local-user");
        updatedUser.Should().NotBeNull();
        updatedUser!.EmailConfirmed.Should().BeFalse();
        (
            await verificationUserManager.CheckPasswordAsync(updatedUser, "updated-password")
        ).Should().BeTrue();
        (
            await verificationUserManager.CheckPasswordAsync(updatedUser, "password")
        ).Should().BeFalse();
    }

    [Fact]
    public async Task DisablingTwoFactorAuthentication_KeepsTheUserAuthenticated()
    {
        var builder = WebApplication.CreateBuilder();
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(databaseName)
        );
        builder.Services.AddDataProtection();
        builder.Services.AddAuthorization();
        builder.Services.AddBudgetBoardAuthentication();
        builder
            .Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 3;
                options.Password.RequiredUniqueChars = 0;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireDigit = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.SignIn.RequireConfirmedAccount = false;
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddEntityFrameworkStores<UserDataContext>()
            .AddApiEndpoints();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(Mock.Of<IEmailSender<ApplicationUser>>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());

        await using var app = builder.Build();
        app.MyMapIdentityApi<ApplicationUser>(
            new IdentityApiEndpointRouteBuilderOptions
            {
                ExcludeForgotPasswordPost = true,
                ExcludeResetPasswordPost = true,
            }
        );
        app.MapGet(
            "/test/sign-in",
            async (HttpContext context, UserManager<ApplicationUser> userManager) =>
            {
                var user = await userManager.FindByNameAsync("local-user");
                var claims = new List<Claim>
                {
                    new(ClaimTypes.NameIdentifier, user!.Id.ToString()),
                    new(ClaimTypes.Name, user.UserName!),
                    new(
                        new IdentityOptions().ClaimsIdentity.SecurityStampClaimType,
                        await userManager.GetSecurityStampAsync(user)
                    ),
                };
                var identity = new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme);
                await context.SignInAsync(
                    IdentityConstants.ApplicationScheme,
                    new ClaimsPrincipal(identity),
                    new AuthenticationProperties { IsPersistent = true }
                );
                return TypedResults.Ok();
            }
        );
        app.UseAuthentication();
        app.UseAuthorization();
        app.Urls.Add("http://127.0.0.1:0");

        using (var scope = app.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "local-user" };
            (await userManager.CreateAsync(user, "password")).Succeeded.Should().BeTrue();
            (await userManager.SetTwoFactorEnabledAsync(user, true)).Succeeded.Should().BeTrue();
        }

        await app.StartAsync();
        var server = app.Services.GetRequiredService<IServer>();
        var serverAddress = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var cookieContainer = new CookieContainer();
        using var handler = new HttpClientHandler { CookieContainer = cookieContainer };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(serverAddress) };

        (await client.GetAsync("/test/sign-in")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/manage/info")).StatusCode.Should().Be(HttpStatusCode.OK);

        var disableTwoFactorResponse = await client.PostAsJsonAsync(
            "/api/manage/2fa",
            new { enable = false }
        );
        disableTwoFactorResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var verificationScope = app.Services.CreateScope())
        {
            var userManager =
                verificationScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var updatedUser = await userManager.FindByNameAsync("local-user");
            updatedUser.Should().NotBeNull();
            (await userManager.GetTwoFactorEnabledAsync(updatedUser!)).Should().BeFalse();
        }

        (await client.GetAsync("/api/manage/info"))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResendConfirmationEmail_SendsOnlyForUnconfirmedUsers()
    {
        var builder = WebApplication.CreateBuilder();
        var databaseName = Guid.NewGuid().ToString();
        var emailSender = new Mock<IEmailSender<ApplicationUser>>();
        emailSender
            .Setup(sender =>
                sender.SendConfirmationLinkAsync(
                    It.IsAny<ApplicationUser>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                )
            )
            .Returns(Task.CompletedTask);
        builder.Services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(databaseName)
        );
        builder.Services.AddDataProtection();
        builder.Services.AddBudgetBoardAuthentication();
        builder
            .Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddEntityFrameworkStores<UserDataContext>()
            .AddApiEndpoints();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(emailSender.Object);
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());

        await using var app = builder.Build();
        app.MyMapIdentityApi<ApplicationUser>(
            new IdentityApiEndpointRouteBuilderOptions
            {
                ExcludeRegisterPost = true,
                ExcludeLoginPost = true,
                ExcludeForgotPasswordPost = true,
                ExcludeResetPasswordPost = true,
                ExcludeManageGroup = true,
            }
        );
        app.Urls.Add("http://127.0.0.1:0");

        using (var scope = app.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = "local-user",
                Email = "local-user@example.com",
                EmailConfirmed = false,
            };
            (await userManager.CreateAsync(user)).Succeeded.Should().BeTrue();
            var confirmedUser = new ApplicationUser
            {
                UserName = "confirmed-user",
                Email = "confirmed-user@example.com",
                EmailConfirmed = true,
            };
            (await userManager.CreateAsync(confirmedUser)).Succeeded.Should().BeTrue();
        }

        await app.StartAsync();
        var server = app.Services.GetRequiredService<IServer>();
        var serverAddress = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(serverAddress) };

        var resendResponse = await client.PostAsJsonAsync(
            "/api/resendConfirmationEmail",
            new { username = "local-user" }
        );
        resendResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        emailSender.Verify(
            sender =>
                sender.SendConfirmationLinkAsync(
                    It.Is<ApplicationUser>(user => user.UserName == "local-user"),
                    "local-user@example.com",
                    It.IsAny<string>()
                ),
            Times.Once
        );

        var confirmedUserResponse = await client.PostAsJsonAsync(
            "/api/resendConfirmationEmail",
            new { username = "confirmed-user" }
        );
        confirmedUserResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        emailSender.Verify(
            sender =>
                sender.SendConfirmationLinkAsync(
                    It.IsAny<ApplicationUser>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                ),
            Times.Once
        );

        var unknownUserResponse = await client.PostAsJsonAsync(
            "/api/resendConfirmationEmail",
            new { username = "missing-user" }
        );
        unknownUserResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        emailSender.Verify(
            sender =>
                sender.SendConfirmationLinkAsync(
                    It.IsAny<ApplicationUser>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Login_SendsLockoutEmailWhenFailedAttemptLocksAccount()
    {
        var builder = WebApplication.CreateBuilder();
        var databaseName = Guid.NewGuid().ToString();
        var emailSender = new Mock<IEmailSender>();
        emailSender
            .Setup(sender =>
                sender.SendEmailAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                )
            )
            .Returns(Task.CompletedTask);
        builder.Services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(databaseName)
        );
        builder.Services.AddDataProtection();
        builder.Services.AddBudgetBoardAuthentication();
        builder
            .Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 3;
                options.Password.RequiredUniqueChars = 0;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireDigit = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.Lockout.MaxFailedAccessAttempts = 1;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddEntityFrameworkStores<UserDataContext>()
            .AddApiEndpoints();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(Mock.Of<IEmailSender<ApplicationUser>>());
        builder.Services.AddSingleton(emailSender.Object);
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());

        await using var app = builder.Build();
        app.MyMapIdentityApi<ApplicationUser>(
            new IdentityApiEndpointRouteBuilderOptions
            {
                ExcludeRegisterPost = true,
                ExcludeForgotPasswordPost = true,
                ExcludeResetPasswordPost = true,
                ExcludeManageGroup = true,
            }
        );
        app.UseAuthentication();
        app.Urls.Add("http://127.0.0.1:0");

        using (var scope = app.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = "locked-user",
                Email = "locked-user@example.com",
            };
            (await userManager.CreateAsync(user, "password")).Succeeded.Should().BeTrue();
            user.LockoutEnabled.Should().BeTrue();
        }

        await app.StartAsync();
        var server = app.Services.GetRequiredService<IServer>();
        var serverAddress = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(serverAddress) };

        var failedLogin = await client.PostAsJsonAsync(
            "/api/login",
            new { username = "locked-user", password = "wrong-password" }
        );
        failedLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        emailSender.Verify(
            sender =>
                sender.SendEmailAsync(
                    "locked-user@example.com",
                    "AccountLockedOutEmailSubject",
                    "AccountLockedOutEmailBody"
                ),
            Times.Once
        );

        var lockedLogin = await client.PostAsJsonAsync(
            "/api/login",
            new { username = "locked-user", password = "wrong-password" }
        );
        lockedLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        emailSender.Verify(
            sender =>
                sender.SendEmailAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                ),
            Times.Once
        );
    }
}
