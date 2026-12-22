using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.RateLimiting;
using BudgetBoard.Database.Models;
using BudgetBoard.WebAPI.Controllers;
using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class InboxNotificationStreamTests
{
    [Fact]
    public async Task Stream_Authenticates_ReleasesAdmission_AndClosesForMaintenance()
    {
        var user = new ApplicationUser { UserName = "stream-test" };
        var manager = new Mock<UserManager<ApplicationUser>>(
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
        manager.Setup(item => item.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(user);
        manager
            .Setup(item => item.GetUserId(It.IsAny<ClaimsPrincipal>()))
            .Returns(user.Id.ToString());
        var activeLeases = 0;
        var maintenance = false;
        var coordinator = new Mock<IDatabaseOperationCoordinator>();
        coordinator
            .SetupGet(item => item.MaintenanceMarkerExists)
            .Returns(() => Volatile.Read(ref maintenance));
        coordinator
            .Setup(item =>
                item.TryAcquireApplicationRequestLockAsync(It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(() =>
            {
                Interlocked.Increment(ref activeLeases);
                return (IAsyncDisposable?)
                    new CallbackLease(() => Interlocked.Decrement(ref activeLeases));
            });

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder
            .Services.AddAuthentication("test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(manager.Object);
        builder.Services.AddSingleton(coordinator.Object);
        builder.Services.AddSingleton<InboxNotificationBroadcaster>();
        builder.Services.AddSingleton(Mock.Of<IInboxNotificationService>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiLogStrings>());
        builder.Services.AddSingleton(TestHelper.CreateMockLocalizer<ApiResponseStrings>());
        builder.Services.AddSingleton<PartitionedRateLimiter<HttpContext>>(_ =>
            PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetConcurrencyLimiter(
                    "all",
                    _ => new ConcurrencyLimiterOptions { PermitLimit = 1, QueueLimit = 0 }
                )
            )
        );
        builder.Services.AddTransient<InboxNotificationController>();
        await using var app = builder.Build();
        app.UseRouting();
        app.UseMiddleware<DatabaseOperationLockMiddleware>();
        app.UseAuthentication();
        app.UseMiddleware<MustChangePasswordMiddleware>();
        app.UseAuthorization();
        app.UseMiddleware<DatabaseMaintenanceMiddleware>();
        app.MapGet(
                "/stream",
                async (HttpContext context, InboxNotificationController controller) =>
                {
                    controller.ControllerContext = new ControllerContext { HttpContext = context };
                    await controller.Stream(context.RequestAborted);
                }
            )
            .RequireAuthorization();
        app.MapGet("/probe", () => Results.Ok()).RequireAuthorization();
        await app.StartAsync();
        var address = app
            .Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(address) };

        using (var unauthorized = await client.GetAsync("/stream"))
        {
            unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Test", "valid");
        user.MustChangePassword = true;
        using (var blocked = await client.GetAsync("/stream"))
        {
            blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        user.MustChangePassword = false;
        using var response = await client.GetAsync(
            "/stream",
            HttpCompletionOption.ResponseHeadersRead
        );
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)))
            .Should()
            .Be("retry: 3000");
        (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5))).Should().BeEmpty();
        Volatile.Read(ref activeLeases).Should().Be(0);

        using (var probe = await client.GetAsync("/probe"))
        {
            probe.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        app.Services.GetRequiredService<InboxNotificationBroadcaster>().Publish(user.Id);
        (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)))
            .Should()
            .Be("event: changed");
        (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5))).Should().Be("data: 1");
        Volatile.Write(ref maintenance, true);
        await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Volatile.Read(ref activeLeases).Should().Be(0);
    }

    private sealed class CallbackLease(Action release) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            release();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder
    ) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (Request.Headers.Authorization != "Test valid")
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var principal = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "test")], Scheme.Name)
            );
            return Task.FromResult(
                AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name))
            );
        }
    }
}
