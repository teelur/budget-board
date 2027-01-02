using System.Text.Json;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Models.Widgets.NetWorthWidget;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

public class NetWorthWidgetGroupServiceTests
{
    #region Concurrent changes
    [Fact]
    public async Task CreateNetWorthWidgetGroupAsync_WhenAnotherChangeIsSavedWhileWaiting_KeepsBoth()
    {
        var helper = new TestHelper();
        var widgetSettings = new WidgetSettings
        {
            WidgetType = "NetWorth",
            Configuration = JsonSerializer.Serialize(new NetWorthWidgetConfiguration()),
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.WidgetSettings.Add(widgetSettings);
        await helper.UserDataContext.SaveChangesAsync();

        // A second request has its own context on the same database.
        await using var requestContext = new UserDataContext(
            (DbContextOptions<UserDataContext>)
                helper.UserDataContext.GetService<IDbContextOptions>()
        );
        var service = new NetWorthWidgetGroupService(
            Mock.Of<ILogger<INetWorthWidgetGroupService>>(),
            requestContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var otherRequest = await NetWorthWidgetConfigurationLock.AcquireLockAsync(
            widgetSettings.ID
        );
        var create = service.CreateNetWorthWidgetGroupAsync(
            helper.demoUser.Id,
            new NetWorthWidgetGroupCreateRequest { WidgetSettingsId = widgetSettings.ID }
        );
        widgetSettings.Configuration = JsonSerializer.Serialize(
            new NetWorthWidgetConfiguration
            {
                Groups = [new NetWorthWidgetGroup { Index = 0, Lines = [] }],
            }
        );
        await helper.UserDataContext.SaveChangesAsync();
        otherRequest.Dispose();
        await create;

        await helper.UserDataContext.Entry(widgetSettings).ReloadAsync();
        JsonSerializer
            .Deserialize<NetWorthWidgetConfiguration>(widgetSettings.Configuration!)!
            .Groups.Select(g => g.Index)
            .Should()
            .Equal(0, 1);
    }

    [Fact]
    public async Task AcquireLockAsync_WhenReleasedAndReacquiredConcurrently_HoldsOneAtATime()
    {
        var widgetSettingsId = Guid.NewGuid();
        var holders = 0;
        var mostHolders = 0;

        await Task.WhenAll(
            Enumerable
                .Range(0, 8)
                .Select(_ =>
                    Task.Run(async () =>
                    {
                        for (var i = 0; i < 5000; i++)
                        {
                            using var held =
                                await NetWorthWidgetConfigurationLock.AcquireLockAsync(
                                    widgetSettingsId
                                );
                            var current = Interlocked.Increment(ref holders);
                            mostHolders = Math.Max(mostHolders, current);
                            Interlocked.Decrement(ref holders);
                        }
                    })
                )
        );

        mostHolders.Should().Be(1);
    }
    #endregion

    #region CreateNetWorthWidgetGroupAsync
    [Fact]
    public async Task CreateNetWorthWidgetGroupAsync_WhenValidData_ShouldCreateNewGroup()
    {
        // Arrange
        var helper = new TestHelper();

        var netWorthWidgetGroupService = new NetWorthWidgetGroupService(
            Mock.Of<ILogger<INetWorthWidgetGroupService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var widgetSettings = new WidgetSettings
        {
            WidgetType = "NetWorth",
            Configuration = JsonSerializer.Serialize(
                WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration
            ),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widgetSettings);
        await helper.UserDataContext.SaveChangesAsync();

        var request = new NetWorthWidgetGroupCreateRequest { WidgetSettingsId = widgetSettings.ID };
        var expectedIndex = WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration.Groups.Count();

        // Act
        await netWorthWidgetGroupService.CreateNetWorthWidgetGroupAsync(
            helper.demoUser.Id,
            request
        );

        // Assert
        var updatedWidgetSettings = helper.UserDataContext.WidgetSettings.First(ws =>
            ws.ID == widgetSettings.ID
        );
        var updatedConfiguration = JsonSerializer.Deserialize<NetWorthWidgetConfiguration>(
            updatedWidgetSettings.Configuration!
        )!;
        updatedConfiguration.Should().NotBeNull();

        var newGroup = updatedConfiguration.Groups.SingleOrDefault(g => g.Index == expectedIndex);
        newGroup.Should().NotBeNull();
        newGroup.Lines.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateNetWorthWidgetGroupAsync_WhenWidgetSettingsDontExist_ShouldThrowWidgetSettingsNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();

        var netWorthWidgetGroupService = new NetWorthWidgetGroupService(
            Mock.Of<ILogger<INetWorthWidgetGroupService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var request = new NetWorthWidgetGroupCreateRequest { WidgetSettingsId = Guid.NewGuid() };

        // Act
        var act = async () =>
            await netWorthWidgetGroupService.CreateNetWorthWidgetGroupAsync(
                helper.demoUser.Id,
                request
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("WidgetSettingsNotFoundError");
    }

    [Fact]
    public async Task CreateNetWorthWidgetGroupAsync_WhenUserDoesntExist_ShouldThrowInvalidUserError()
    {
        // Arrange
        var helper = new TestHelper();

        var netWorthWidgetGroupService = new NetWorthWidgetGroupService(
            Mock.Of<ILogger<INetWorthWidgetGroupService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var request = new NetWorthWidgetGroupCreateRequest { WidgetSettingsId = Guid.NewGuid() };

        // Act
        var act = async () =>
            await netWorthWidgetGroupService.CreateNetWorthWidgetGroupAsync(
                Guid.NewGuid(),
                request
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidUserError");
    }

    [Fact]
    public async Task CreateNetWorthWidgetGroupAsync_WhenConfigurationIsNull_ShouldThrowWidgetConfigurationNullError()
    {
        // Arrange
        var helper = new TestHelper();

        var netWorthWidgetGroupService = new NetWorthWidgetGroupService(
            Mock.Of<ILogger<INetWorthWidgetGroupService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var widgetSettings = new WidgetSettings
        {
            WidgetType = "NetWorth",
            Configuration = null,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widgetSettings);
        await helper.UserDataContext.SaveChangesAsync();

        var request = new NetWorthWidgetGroupCreateRequest { WidgetSettingsId = widgetSettings.ID };

        // Act
        var act = async () =>
            await netWorthWidgetGroupService.CreateNetWorthWidgetGroupAsync(
                helper.demoUser.Id,
                request
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("WidgetConfigurationNullError");
    }
    #endregion

    #region ReorderNetWorthWidgetGroupsAsync
    [Fact]
    public async Task ReorderNetWorthWidgetGroupsAsync_WhenValidData_ShouldReorderGroups()
    {
        // Arrange
        var helper = new TestHelper();

        var netWorthWidgetGroupService = new NetWorthWidgetGroupService(
            Mock.Of<ILogger<INetWorthWidgetGroupService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var widgetSettings = new WidgetSettings
        {
            WidgetType = "NetWorth",
            Configuration = JsonSerializer.Serialize(
                WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration
            ),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widgetSettings);
        await helper.UserDataContext.SaveChangesAsync();

        var groupIdsInNewOrder = WidgetSettingsHelpers
            .DefaultNetWorthWidgetConfiguration.Groups.Select(g => g.ID)
            .Reverse()
            .ToList();

        var request = new NetWorthWidgetGroupReorderRequest
        {
            WidgetSettingsId = widgetSettings.ID,
            OrderedGroupIds = groupIdsInNewOrder,
        };

        // Act
        await netWorthWidgetGroupService.ReorderNetWorthWidgetGroupsAsync(
            helper.demoUser.Id,
            request
        );

        // Assert
        var updatedWidgetSettings = helper.UserDataContext.WidgetSettings.First(ws =>
            ws.ID == widgetSettings.ID
        );
        var updatedConfiguration = JsonSerializer.Deserialize<NetWorthWidgetConfiguration>(
            updatedWidgetSettings.Configuration!
        )!;
        updatedConfiguration.Should().NotBeNull();

        var updatedGroupIds = updatedConfiguration.Groups.Select(g => g.ID).ToList();
        updatedGroupIds.Should().NotBeNull();
        updatedGroupIds
            .Should()
            .BeEquivalentTo(groupIdsInNewOrder, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task ReorderNetWorthWidgetGroupsAsync_WhenInvalidGroupId_ShouldThrowNetWorthWidgetGroupNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();

        var netWorthWidgetGroupService = new NetWorthWidgetGroupService(
            Mock.Of<ILogger<INetWorthWidgetGroupService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var widgetSettings = new WidgetSettings
        {
            WidgetType = "NetWorth",
            Configuration = JsonSerializer.Serialize(
                WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration
            ),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widgetSettings);
        await helper.UserDataContext.SaveChangesAsync();

        var invalidGroupId = Guid.NewGuid();
        var groupIdsInNewOrder = WidgetSettingsHelpers
            .DefaultNetWorthWidgetConfiguration.Groups.Select(g => g.ID)
            .Append(invalidGroupId)
            .ToList();

        var request = new NetWorthWidgetGroupReorderRequest
        {
            WidgetSettingsId = widgetSettings.ID,
            OrderedGroupIds = groupIdsInNewOrder,
        };

        // Act
        var act = async () =>
            await netWorthWidgetGroupService.ReorderNetWorthWidgetGroupsAsync(
                helper.demoUser.Id,
                request
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("NetWorthWidgetGroupNotFoundError");
    }
    #endregion
}
