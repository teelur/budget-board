using System.Text.Json;
using System.Text.Json.Nodes;
using Bogus;
using BudgetBoard.Database.Models;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Models.Widgets.AccountsWidget;
using BudgetBoard.Service.Models.Widgets.MetricWidget;
using BudgetBoard.Service.Models.Widgets.NetWorthWidget;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class WidgetSettingsServiceTests
{
    private static readonly string[] items = ["Checking", "Savings", "Credit Card", "Loan"];
    public static IEnumerable<object[]> DefaultWidgetConfigurations =>
        [
            [WidgetTypes.Accounts, JsonSerializer.Serialize(new { accountIds = new List<Guid>() })],
            [
                WidgetTypes.NetWorth,
                JsonSerializer.Serialize(WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration),
            ],
            [
                WidgetTypes.Metric,
                JsonSerializer.Serialize(WidgetSettingsHelpers.DefaultMetricWidgetConfiguration),
            ],
            [WidgetTypes.Flows, "{\"monthCount\":1}"],
            [
                WidgetTypes.TransactionTrends,
                "{\"categoryValues\":[],\"transactionType\":\"expense\",\"showProjections\":true}",
            ],
            [
                WidgetTypes.SpendingTrends,
                "{\"categoryValues\":[],\"transactionType\":\"expense\",\"showProjections\":true}",
            ],
        ];

    private static WidgetSettingsService CreateService(TestHelper helper) =>
        new(
            Mock.Of<ILogger<IWidgetSettingsService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

    private static string NormalizeJsonWithoutIds(string configuration)
    {
        var root = JsonNode.Parse(configuration)!;
        RemoveIds(root);
        return root.ToJsonString();
    }

    private static void RemoveIds(JsonNode node)
    {
        if (node is JsonObject jsonObject)
        {
            foreach (var property in jsonObject.ToList())
            {
                if (string.Equals(property.Key, "id", StringComparison.OrdinalIgnoreCase))
                {
                    jsonObject.Remove(property.Key);
                }
                else if (property.Value is not null)
                {
                    RemoveIds(property.Value);
                }
            }
        }
        else if (node is JsonArray jsonArray)
        {
            foreach (var item in jsonArray)
            {
                if (item is not null)
                {
                    RemoveIds(item);
                }
            }
        }
    }

    #region CreateWidgetSettingsAsync
    [Fact]
    public async Task CreateWidgetSettingsAsync_WhenValidData_ShouldCreateSettings()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var request = new WidgetSettingsCreateRequest
        {
            WidgetType = WidgetTypes.NetWorth,
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
        };

        // Act
        await service.CreateWidgetSettingsAsync(helper.demoUser.Id, request);

        // Assert
        var settings = helper.UserDataContext.WidgetSettings.SingleOrDefault(ws =>
            ws.UserID == helper.demoUser.Id
        );
        settings.Should().NotBeNull();
        settings.WidgetType.Should().Be(WidgetTypes.NetWorth);
        settings.LgX.Should().Be(0);
        settings.LgY.Should().Be(5);
        settings.LgW.Should().Be(4);
        settings.LgH.Should().Be(5);
        settings.SmY.Should().Be(5);
        settings.SmH.Should().Be(5);
    }

    [Fact]
    public async Task CreateWidgetSettingsAsync_WhenMetricTypeAndNoLayoutProvided_ShouldUseMetricDefaults()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var request = new WidgetSettingsCreateRequest { WidgetType = WidgetTypes.Metric };

        // Act
        await service.CreateWidgetSettingsAsync(helper.demoUser.Id, request);

        // Assert
        var settings = helper.UserDataContext.WidgetSettings.SingleOrDefault(ws =>
            ws.UserID == helper.demoUser.Id
        );

        settings.Should().NotBeNull();
        settings!.WidgetType.Should().Be(WidgetTypes.Metric);
        settings.LgX.Should().Be(4);
        settings.LgY.Should().Be(0);
        settings.LgW.Should().Be(2);
        settings.LgH.Should().Be(6);
        settings.SmY.Should().Be(30);
        settings.SmH.Should().Be(6);
        settings
            .Configuration.Should()
            .Be(JsonSerializer.Serialize(WidgetSettingsHelpers.DefaultMetricWidgetConfiguration));
    }

    [Fact]
    public async Task CreateWidgetSettingsAsync_WhenFlowsTypeAndNoLayoutProvided_ShouldUseFlowsDefaults()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        // Act
        await service.CreateWidgetSettingsAsync(
            helper.demoUser.Id,
            new WidgetSettingsCreateRequest { WidgetType = WidgetTypes.Flows }
        );

        // Assert
        var settings = helper.UserDataContext.WidgetSettings.Single(ws =>
            ws.UserID == helper.demoUser.Id
        );
        settings.WidgetType.Should().Be("Flows");
        settings.LgX.Should().Be(0);
        settings.LgY.Should().Be(33);
        settings.LgW.Should().Be(12);
        settings.LgH.Should().Be(24);
        settings.SmY.Should().Be(63);
        settings.SmH.Should().Be(24);
        settings.Configuration.Should().Be("{\"monthCount\":1}");
    }

    [Theory]
    [InlineData(WidgetTypes.TransactionTrends)]
    [InlineData(WidgetTypes.SpendingTrends)]
    public async Task CreateWidgetSettingsAsync_WhenTransactionTrendsType_ShouldUseDefaults(
        string widgetType
    )
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        // Act
        await service.CreateWidgetSettingsAsync(
            helper.demoUser.Id,
            new WidgetSettingsCreateRequest { WidgetType = widgetType }
        );

        // Assert
        var settings = helper.UserDataContext.WidgetSettings.Single();
        settings.WidgetType.Should().Be(widgetType);
        settings.LgX.Should().Be(4);
        settings.LgY.Should().Be(17);
        settings.LgW.Should().Be(8);
        settings.LgH.Should().Be(16);
        settings.SmY.Should().Be(47);
        settings.SmH.Should().Be(16);
        settings
            .Configuration.Should()
            .Be(
                "{\"categoryValues\":[],\"transactionType\":\"expense\",\"showProjections\":true}"
            );
    }

    [Fact]
    public async Task CreateWidgetSettingsAsync_WhenDefaultLayoutNotFound_ShouldReturnGenericDefaultLayout()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var request = new WidgetSettingsCreateRequest { WidgetType = "unknown" };

        // Act
        await service.CreateWidgetSettingsAsync(helper.demoUser.Id, request);

        // Assert
        var settings = helper.UserDataContext.WidgetSettings.SingleOrDefault(ws =>
            ws.UserID == helper.demoUser.Id
        );

        settings.Should().NotBeNull();
        settings!.WidgetType.Should().Be("unknown");
        settings.LgX.Should().Be(0); // Generic default layout values
        settings.LgY.Should().Be(0);
        settings.LgW.Should().Be(4);
        settings.LgH.Should().Be(5);
        settings.SmY.Should().Be(0);
        settings.SmH.Should().Be(5);
    }
    #endregion

    #region ReadWidgetSettingsAsync
    [Fact]
    public async Task ReadWidgetSettingsAsync_WhenSettingsExist_ShouldReturnSettings()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var existingSettings = new WidgetSettings
        {
            WidgetType = WidgetTypes.NetWorth,
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
            Configuration = JsonSerializer.Serialize(
                new NetWorthWidgetConfiguration
                {
                    Groups =
                    [
                        new NetWorthWidgetGroup
                        {
                            Index = 0,
                            Lines = new Faker<NetWorthWidgetLine>()
                                .RuleFor(l => l.Name, f => f.Finance.AccountName())
                                .RuleFor(
                                    l => l.Categories,
                                    f =>
                                        [
                                            new NetWorthWidgetCategory
                                            {
                                                ID = Guid.NewGuid(),
                                                Value = f.PickRandom(items),
                                                Type = "Account",
                                                Subtype = "Category",
                                            },
                                        ]
                                )
                                .RuleFor(l => l.Index, f => f.Random.Int(0, 10))
                                .Generate(3),
                        },
                    ],
                }
            ),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(existingSettings);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        var settings = await service.ReadWidgetSettingsAsync(helper.demoUser.Id);

        // Assert
        settings
            .Single()
            .Should()
            .BeEquivalentTo(
                new WidgetResponse
                {
                    ID = existingSettings.ID,
                    WidgetType = existingSettings.WidgetType,
                    LgX = existingSettings.LgX,
                    LgY = existingSettings.LgY,
                    LgW = existingSettings.LgW,
                    LgH = existingSettings.LgH,
                    SmY = existingSettings.SmY,
                    SmH = existingSettings.SmH,
                    Configuration = existingSettings.Configuration ?? string.Empty,
                    UserID = existingSettings.UserID,
                }
            );
    }

    [Fact]
    public async Task ReadWidgetSettingsAsync_WhenNoSettingsExist_ShouldReturnEmptyCollection()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        // Act
        var settings = await service.ReadWidgetSettingsAsync(helper.demoUser.Id);

        // Assert
        settings.Should().NotBeNull();
        settings.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadWidgetSettingsAsync_WhenFlowsWidgetExists_ShouldReturnSerializedContract()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Flows,
            LgX = 0,
            LgY = 33,
            LgW = 12,
            LgH = 24,
            SmY = 63,
            SmH = 24,
            Configuration = "{\"monthCount\":1}",
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        var response = (await service.ReadWidgetSettingsAsync(helper.demoUser.Id)).Single();

        // Assert
        response.ID.Should().Be(widget.ID);
        response.WidgetType.Should().Be("Flows");
        response.LgX.Should().Be(0);
        response.LgY.Should().Be(33);
        response.LgW.Should().Be(12);
        response.LgH.Should().Be(24);
        response.SmY.Should().Be(63);
        response.SmH.Should().Be(24);
        response.Configuration.Should().Be("{\"monthCount\":1}");
        response.UserID.Should().Be(helper.demoUser.Id);
    }

    [Theory]
    [MemberData(nameof(DefaultWidgetConfigurations))]
    public async Task ReadWidgetSettingsAsync_WhenConfigurationIsEmpty_ShouldReturnDefaultConfiguration(
        string widgetType,
        string expectedConfiguration
    )
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var existingWidget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = widgetType,
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
            Configuration = string.Empty,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(existingWidget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        var settings = await service.ReadWidgetSettingsAsync(helper.demoUser.Id);

        // Assert
        settings.Should().NotBeNull();
        settings.Should().ContainSingle();
        var setting = settings.Single();
        setting.ID.Should().Be(existingWidget.ID);
        setting.WidgetType.Should().Be(widgetType);
        NormalizeJsonWithoutIds(setting.Configuration)
            .Should()
            .Be(NormalizeJsonWithoutIds(expectedConfiguration));
        setting.UserID.Should().Be(helper.demoUser.Id);
    }

    [Fact]
    public async Task ReadWidgetSettingsAsync_WhenConfigurationIsNull_ShouldReturnDefaultConfiguration()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var existingWidget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Metric,
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
            Configuration = null,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(existingWidget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        var settings = await service.ReadWidgetSettingsAsync(helper.demoUser.Id);

        // Assert
        settings.Should().ContainSingle();
        NormalizeJsonWithoutIds(settings.Single().Configuration)
            .Should()
            .Be(
                NormalizeJsonWithoutIds(
                    JsonSerializer.Serialize(WidgetSettingsHelpers.DefaultMetricWidgetConfiguration)
                )
            );
    }

    [Fact]
    public async Task ReadWidgetSettingsAsync_WhenConfigurationIsEmptyAndNoDefaultExists_ShouldReturnEmptyConfiguration()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var existingWidget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = "unknown",
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
            Configuration = string.Empty,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(existingWidget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        var settings = await service.ReadWidgetSettingsAsync(helper.demoUser.Id);

        // Assert
        settings.Should().ContainSingle();
        settings.Single().Configuration.Should().BeEmpty();
    }
    #endregion

    #region UpdateWidgetSettingsAsync
    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhileTheConfigurationIsBeingEdited_Waits()
    {
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            WidgetType = WidgetTypes.NetWorth,
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        var otherEdit = await NetWorthWidgetConfigurationLock.AcquireLockAsync(widget.ID);
        var update = service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [
                new WidgetSettingsUpdateRequest
                {
                    ID = widget.ID,
                    Configuration = new OptionalField<JsonElement?>(null),
                },
            ]
        );

        update.IsCompleted.Should().BeFalse();
        otherEdit.Dispose();
        await update.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenValidData_ShouldUpdateWidgetSettings()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var existingSettings = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.NetWorth,
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
            Configuration = JsonSerializer.Serialize(
                WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration
            ),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(existingSettings);
        await helper.UserDataContext.SaveChangesAsync();

        var updatedConfig = new NetWorthWidgetConfiguration
        {
            Groups =
            [
                new NetWorthWidgetGroup
                {
                    Index = 0,
                    Lines = new Faker<NetWorthWidgetLine>()
                        .RuleFor(l => l.Name, f => f.Finance.AccountName())
                        .RuleFor(
                            l => l.Categories,
                            f =>
                                [
                                    new NetWorthWidgetCategory
                                    {
                                        ID = Guid.NewGuid(),
                                        Value = f.PickRandom(items),
                                        Type = "Account",
                                        Subtype = "Category",
                                    },
                                ]
                        )
                        .RuleFor(l => l.Index, f => f.Random.Int(0, 10))
                        .Generate(3),
                },
            ],
        };

        var updateRequest = new WidgetSettingsUpdateRequest
        {
            ID = existingSettings.ID,
            LgX = 4,
            LgY = 0,
            LgW = 8,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            Configuration = JsonSerializer.SerializeToElement(updatedConfig),
        };

        // Act
        await service.UpdateWidgetSettingsAsync(helper.demoUser.Id, [updateRequest]);

        // Assert
        var updated = helper.UserDataContext.WidgetSettings.SingleOrDefault(ws =>
            ws.ID == existingSettings.ID && ws.UserID == helper.demoUser.Id
        );
        updated.Should().NotBeNull();
        updated.LgX.Should().Be(4);
        updated.LgY.Should().Be(0);
        updated.LgW.Should().Be(8);
        updated.LgH.Should().Be(5);
        updated.SmY.Should().Be(0);
        updated.SmH.Should().Be(5);
        updated.Configuration.Should().Be(JsonSerializer.Serialize(updatedConfig));
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenWidgetDoesNotExist_ShouldThrowWidgetSettingsNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var updateRequest = new WidgetSettingsUpdateRequest
        {
            ID = Guid.NewGuid(),
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            Configuration = JsonSerializer.SerializeToElement(
                new NetWorthWidgetConfiguration { Groups = [] }
            ),
        };

        // Act
        var action = async () =>
            await service.UpdateWidgetSettingsAsync(helper.demoUser.Id, [updateRequest]);

        // Assert
        await action
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("WidgetSettingsNotFoundError");
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenMultipleValidData_ShouldUpdateValues()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var widget1 = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Accounts,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };
        var widget2 = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.NetWorth,
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.AddRange(widget1, widget2);
        await helper.UserDataContext.SaveChangesAsync();

        var batchRequests = new List<WidgetSettingsUpdateRequest>
        {
            new()
            {
                ID = widget1.ID,
                LgX = 8,
                LgY = 0,
                LgW = 4,
                LgH = 3,
                SmY = 0,
                SmH = 3,
            },
            new()
            {
                ID = widget2.ID,
                LgX = 0,
                LgY = 3,
                LgW = 8,
                LgH = 6,
                SmY = 3,
                SmH = 6,
            },
        };

        // Act
        await service.UpdateWidgetSettingsAsync(helper.demoUser.Id, batchRequests);

        // Assert
        var updated1 = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widget1.ID);
        updated1.LgX.Should().Be(8);
        updated1.LgY.Should().Be(0);
        updated1.LgW.Should().Be(4);
        updated1.LgH.Should().Be(3);
        updated1.SmY.Should().Be(0);
        updated1.SmH.Should().Be(3);

        var updated2 = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widget2.ID);
        updated2.LgX.Should().Be(0);
        updated2.LgY.Should().Be(3);
        updated2.LgW.Should().Be(8);
        updated2.LgH.Should().Be(6);
        updated2.SmY.Should().Be(3);
        updated2.SmH.Should().Be(6);
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenMetricWidgetConfigurationNull_ShouldRestoreMetricDefaultMarkup()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var metricWidget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Metric,
            LgX = 9,
            LgY = 0,
            LgW = 3,
            LgH = 8,
            SmY = 0,
            SmH = 6,
            Configuration = JsonSerializer.Serialize(new { markup = "custom metric markup" }),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(metricWidget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            new List<WidgetSettingsUpdateRequest>
            {
                new() { ID = metricWidget.ID, Configuration = null },
            }
        );

        // Assert
        var updated = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == metricWidget.ID);
        updated
            .Configuration.Should()
            .Be(JsonSerializer.Serialize(WidgetSettingsHelpers.DefaultMetricWidgetConfiguration));
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenNetWorthConfigurationIsInvalid_ShouldThrowWidgetConfigurationDeserializationError()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var existingSettings = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.NetWorth,
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
            Configuration = JsonSerializer.Serialize(
                WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration
            ),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(existingSettings);
        await helper.UserDataContext.SaveChangesAsync();

        var invalidConfig = "{ invalid json }";

        var updateRequest = new WidgetSettingsUpdateRequest
        {
            ID = existingSettings.ID,
            Configuration = JsonSerializer.SerializeToElement(invalidConfig),
        };

        // Act
        var action = async () =>
            await service.UpdateWidgetSettingsAsync(helper.demoUser.Id, [updateRequest]);

        // Assert
        await action
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("WidgetConfigurationDeserializationError");
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenAccountsConfigurationIsValid_ShouldSerializeConfiguration()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Accounts,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };
        var configuration = new AccountsWidgetConfiguration
        {
            AccountIds = [Guid.NewGuid(), Guid.NewGuid()],
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [
                new WidgetSettingsUpdateRequest
                {
                    ID = widget.ID,
                    Configuration = JsonSerializer.SerializeToElement(configuration),
                },
            ]
        );

        // Assert
        helper
            .UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID)
            .Configuration.Should()
            .Be(JsonSerializer.Serialize(configuration));
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenMetricConfigurationIsValid_ShouldSerializeConfiguration()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Metric,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };
        var configuration = new MetricWidgetConfiguration
        {
            Title = "Net Worth",
            Value = "$1,000",
            Label = "Current balance",
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [
                new WidgetSettingsUpdateRequest
                {
                    ID = widget.ID,
                    Configuration = JsonSerializer.SerializeToElement(configuration),
                },
            ]
        );

        // Assert
        helper
            .UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID)
            .Configuration.Should()
            .Be(JsonSerializer.Serialize(configuration));
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenWidgetHasNoTypedConfiguration_ShouldStoreRawJson()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = "CustomWidget",
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };
        var configuration = JsonSerializer.SerializeToElement(new { period = "month" });

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [new WidgetSettingsUpdateRequest { ID = widget.ID, Configuration = configuration }]
        );

        // Assert
        helper
            .UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID)
            .Configuration.Should()
            .Be(configuration.GetRawText());
    }

    [Theory]
    [InlineData(WidgetTypes.TransactionTrends, "income", true, "income")]
    [InlineData(WidgetTypes.SpendingTrends, "income", false, "income")]
    [InlineData(WidgetTypes.TransactionTrends, "expense", false, "expense")]
    [InlineData(WidgetTypes.SpendingTrends, "expense", true, "expense")]
    public async Task UpdateWidgetSettingsAsync_WhenTransactionTrendsConfigurationIsValid_ShouldPreserveIt(
        string widgetType,
        string transactionType,
        bool showProjections,
        string expectedTransactionType
    )
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = widgetType,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };
        var configuration = JsonSerializer.SerializeToElement(
            new
            {
                categoryValues = new[] { "Food" },
                transactionType,
                showProjections,
            }
        );

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [new WidgetSettingsUpdateRequest { ID = widget.ID, Configuration = configuration }]
        );

        // Assert
        helper
            .UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID)
            .Configuration.Should()
            .Be(
                $"{{\"categoryValues\":[\"Food\"],\"transactionType\":\"{expectedTransactionType}\",\"showProjections\":{showProjections.ToString().ToLowerInvariant()}}}"
            );
    }

    [Theory]
    [InlineData(WidgetTypes.TransactionTrends)]
    [InlineData(WidgetTypes.SpendingTrends)]
    public async Task UpdateWidgetSettingsAsync_WhenLegacyTransactionTrendsConfiguration_ShouldEnableProjections(
        string widgetType
    )
    {
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = widgetType,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };
        var configuration = JsonSerializer.SerializeToElement(
            new { categoryValues = new[] { "Food" }, transactionType = "expense" }
        );
        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [new WidgetSettingsUpdateRequest { ID = widget.ID, Configuration = configuration }]
        );

        helper
            .UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID)
            .Configuration.Should()
            .Be(
                "{\"categoryValues\":[\"Food\"],\"transactionType\":\"expense\",\"showProjections\":true}"
            );
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(12)]
    public async Task UpdateWidgetSettingsAsync_WhenFlowsMonthCountIsValid_ShouldSerializeConfiguration(
        int monthCount
    )
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Flows,
            LgX = 2,
            LgY = 7,
            LgW = 10,
            LgH = 18,
            SmY = 9,
            SmH = 18,
            Configuration = "{\"monthCount\":1}",
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [
                new WidgetSettingsUpdateRequest
                {
                    ID = widget.ID,
                    Configuration = JsonSerializer.SerializeToElement(new { monthCount }),
                },
            ]
        );

        // Assert
        helper
            .UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID)
            .Configuration.Should()
            .Be($"{{\"monthCount\":{monthCount}}}");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(13)]
    public async Task UpdateWidgetSettingsAsync_WhenFlowsMonthCountIsOutOfRange_ShouldThrowConfigurationError(
        int monthCount
    )
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Flows,
            Configuration = "{\"monthCount\":1}",
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        var action = async () =>
            await service.UpdateWidgetSettingsAsync(
                helper.demoUser.Id,
                [
                    new WidgetSettingsUpdateRequest
                    {
                        ID = widget.ID,
                        Configuration = JsonSerializer.SerializeToElement(new { monthCount }),
                    },
                ]
            );

        // Assert
        await action
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("WidgetConfigurationDeserializationError");
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenFlowsMonthCountIsDecimal_ShouldThrowConfigurationError()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Flows,
            Configuration = "{\"monthCount\":1}",
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        var action = async () =>
            await service.UpdateWidgetSettingsAsync(
                helper.demoUser.Id,
                [
                    new WidgetSettingsUpdateRequest
                    {
                        ID = widget.ID,
                        Configuration = JsonSerializer.SerializeToElement(new { monthCount = 1.5 }),
                    },
                ]
            );

        // Assert
        await action
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("WidgetConfigurationDeserializationError");
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenFlowsConfigurationIsMissingMonthCount_ShouldUseDefault()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Flows,
            Configuration = "{\"monthCount\":6}",
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [
                new WidgetSettingsUpdateRequest
                {
                    ID = widget.ID,
                    Configuration = JsonSerializer.SerializeToElement(new { }),
                },
            ]
        );

        // Assert
        helper
            .UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID)
            .Configuration.Should()
            .Be("{\"monthCount\":1}");
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenFlowsConfigurationIsNull_ShouldRestoreDefault()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Flows,
            Configuration = "{\"monthCount\":6}",
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [new WidgetSettingsUpdateRequest { ID = widget.ID, Configuration = null }]
        );

        // Assert
        helper
            .UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID)
            .Configuration.Should()
            .Be("{\"monthCount\":1}");
    }

    [Fact]
    public async Task UpdateWidgetSettingsAsync_WhenOnlyFlowsConfigurationChanges_ShouldPreserveLayout()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Flows,
            LgX = 2,
            LgY = 7,
            LgW = 10,
            LgH = 18,
            SmY = 9,
            SmH = 18,
            Configuration = "{\"monthCount\":1}",
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.UpdateWidgetSettingsAsync(
            helper.demoUser.Id,
            [
                new WidgetSettingsUpdateRequest
                {
                    ID = widget.ID,
                    Configuration = JsonSerializer.SerializeToElement(new { monthCount = 6 }),
                },
            ]
        );

        // Assert
        var updated = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widget.ID);
        updated.LgX.Should().Be(2);
        updated.LgY.Should().Be(7);
        updated.LgW.Should().Be(10);
        updated.LgH.Should().Be(18);
        updated.SmY.Should().Be(9);
        updated.SmH.Should().Be(18);
        updated.Configuration.Should().Be("{\"monthCount\":6}");
    }

    [Theory]
    [InlineData(WidgetTypes.Accounts)]
    [InlineData(WidgetTypes.Metric)]
    [InlineData(WidgetTypes.Flows)]
    public async Task UpdateWidgetSettingsAsync_WhenTypedConfigurationIsInvalid_ShouldThrowWidgetConfigurationDeserializationError(
        string widgetType
    )
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = widgetType,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        var action = async () =>
            await service.UpdateWidgetSettingsAsync(
                helper.demoUser.Id,
                [
                    new WidgetSettingsUpdateRequest
                    {
                        ID = widget.ID,
                        Configuration = JsonSerializer.SerializeToElement("invalid configuration"),
                    },
                ]
            );

        // Act and Assert
        await action
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("WidgetConfigurationDeserializationError");
    }

    [Theory]
    [InlineData(WidgetTypes.NetWorth)]
    [InlineData(WidgetTypes.Accounts)]
    [InlineData(WidgetTypes.Metric)]
    [InlineData(WidgetTypes.Flows)]
    public async Task UpdateWidgetSettingsAsync_WhenTypedConfigurationIsJsonNull_ShouldThrowWidgetConfigurationDeserializationError(
        string widgetType
    )
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);
        var widget = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = widgetType,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 0,
            SmH = 5,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(widget);
        await helper.UserDataContext.SaveChangesAsync();

        var action = async () =>
            await service.UpdateWidgetSettingsAsync(
                helper.demoUser.Id,
                [
                    new WidgetSettingsUpdateRequest
                    {
                        ID = widget.ID,
                        Configuration = JsonSerializer.SerializeToElement<object?>(null),
                    },
                ]
            );

        // Act and Assert
        await action
            .Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("WidgetConfigurationDeserializationError");
    }
    #endregion

    #region DeleteWidgetSettingsAsync
    [Fact]
    public async Task DeleteWidgetSettingsAsync_WhenValidData_ShouldDeleteWidgetSettings()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        var existingSettings = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.NetWorth,
            LgX = 0,
            LgY = 5,
            LgW = 4,
            LgH = 5,
            SmY = 5,
            SmH = 5,
            Configuration = JsonSerializer.Serialize(
                WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration
            ),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.Add(existingSettings);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.DeleteWidgetSettingsAsync(helper.demoUser.Id, [existingSettings.ID]);

        // Assert
        var settings = helper.UserDataContext.WidgetSettings.SingleOrDefault(ws =>
            ws.ID == existingSettings.ID && ws.UserID == helper.demoUser.Id
        );
        settings.Should().BeNull();
    }
    #endregion

    #region ResetDashboardToDefaultAsync
    [Fact]
    public async Task ResetDashboardToDefaultAsync_WhenNoWidgetsExist_ShouldCreateDefaultWidgets()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        // Act
        await service.ResetDashboardToDefaultAsync(helper.demoUser.Id);

        // Assert
        var settings = helper
            .UserDataContext.WidgetSettings.Where(ws => ws.UserID == helper.demoUser.Id)
            .ToList();

        settings.Should().HaveSameCount(WidgetSettingsHelpers.DefaultLayouts);
        settings
            .Select(ws => ws.WidgetType)
            .Should()
            .BeEquivalentTo(
                WidgetSettingsHelpers.DefaultLayouts.Select(layout => layout.WidgetType)
            );

        foreach (var layout in WidgetSettingsHelpers.DefaultLayouts)
        {
            var setting = settings.Single(ws => ws.WidgetType == layout.WidgetType);
            setting.LgX.Should().Be(layout.LgX);
            setting.LgY.Should().Be(layout.LgY);
            setting.LgW.Should().Be(layout.LgW);
            setting.LgH.Should().Be(layout.LgH);
            setting.SmY.Should().Be(layout.SmY);
            setting.SmH.Should().Be(layout.SmH);
        }
    }

    [Fact]
    public async Task ResetDashboardToDefaultAsync_WhenWidgetsExist_ShouldReplaceWidgetsAndConfigurations()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        helper.UserDataContext.WidgetSettings.AddRange(
            new WidgetSettings
            {
                WidgetType = WidgetTypes.NetWorth,
                LgX = 99,
                LgY = 99,
                LgW = 1,
                LgH = 1,
                SmY = 99,
                SmH = 1,
                Configuration = "custom-net-worth",
                UserID = helper.demoUser.Id,
            },
            new WidgetSettings
            {
                WidgetType = "Custom",
                Configuration = "custom-widget",
                UserID = helper.demoUser.Id,
            }
        );
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.ResetDashboardToDefaultAsync(helper.demoUser.Id);

        // Assert
        var settings = helper
            .UserDataContext.WidgetSettings.Where(ws => ws.UserID == helper.demoUser.Id)
            .ToList();

        settings.Should().HaveSameCount(WidgetSettingsHelpers.DefaultLayouts);
        settings.Should().NotContain(ws => ws.WidgetType == "Custom");
        settings
            .Single(ws => ws.WidgetType == WidgetTypes.NetWorth)
            .Configuration.Should()
            .Be(JsonSerializer.Serialize(WidgetSettingsHelpers.DefaultNetWorthWidgetConfiguration));
        settings
            .Single(ws => ws.WidgetType == WidgetTypes.Metric)
            .Configuration.Should()
            .Be(JsonSerializer.Serialize(WidgetSettingsHelpers.DefaultMetricWidgetConfiguration));
    }
    #endregion

    #region ResetSmallScreenToLargeScreenLayoutAsync
    [Fact]
    public async Task ResetSmallScreenToLargeScreenLayoutAsync_WhenWidgetsExist_ShouldAssignSmPositionsInLgYOrder()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        // Three widgets at different LgY rows
        var widget1 = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Accounts,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 3,
            SmY = 99,
            SmH = 99,
            UserID = helper.demoUser.Id,
        };
        var widget2 = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.NetWorth,
            LgX = 4,
            LgY = 5,
            LgW = 4,
            LgH = 6,
            SmY = 99,
            SmH = 99,
            UserID = helper.demoUser.Id,
        };
        var widget3 = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.UncategorizedTransactions,
            LgX = 0,
            LgY = 11,
            LgW = 4,
            LgH = 4,
            SmY = 99,
            SmH = 99,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.AddRange(widget1, widget2, widget3);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.ResetSmallScreenToLargeScreenLayoutAsync(helper.demoUser.Id);

        // Assert — SmY should stack by cumulative SmH in ascending (LgY, LgX) order; SmH mirrors LgH
        var result1 = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widget1.ID);
        var result2 = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widget2.ID);
        var result3 = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widget3.ID);

        result1.SmY.Should().Be(0);
        result1.SmH.Should().Be(widget1.LgH);

        result2.SmY.Should().Be(result1.SmY + result1.SmH);
        result2.SmH.Should().Be(widget2.LgH);

        result3.SmY.Should().Be(result2.SmY + result2.SmH);
        result3.SmH.Should().Be(widget3.LgH);
    }

    [Fact]
    public async Task ResetSmallScreenToLargeScreenLayoutAsync_WhenMultipleWidgetsShareSameLgY_ShouldOrderByLgXAndStackByHeight()
    {
        // Arrange
        var helper = new TestHelper();
        var service = CreateService(helper);

        // Two widgets sharing LgY = 0, one widget at LgY = 5
        var widgetA = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.Accounts,
            LgX = 0,
            LgY = 0,
            LgW = 4,
            LgH = 5,
            SmY = 99,
            SmH = 99,
            UserID = helper.demoUser.Id,
        };
        var widgetB = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.NetWorth,
            LgX = 4,
            LgY = 0,
            LgW = 4,
            LgH = 4,
            SmY = 99,
            SmH = 99,
            UserID = helper.demoUser.Id,
        };
        var widgetC = new WidgetSettings
        {
            ID = Guid.NewGuid(),
            WidgetType = WidgetTypes.SpendingTrends,
            LgX = 0,
            LgY = 5,
            LgW = 8,
            LgH = 3,
            SmY = 99,
            SmH = 99,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.WidgetSettings.AddRange(widgetA, widgetB, widgetC);
        await helper.UserDataContext.SaveChangesAsync();

        // Act
        await service.ResetSmallScreenToLargeScreenLayoutAsync(helper.demoUser.Id);

        // Assert — widgets are ordered by (LgY, LgX) and stacked by cumulative SmH
        var resultA = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widgetA.ID);
        var resultB = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widgetB.ID);
        var resultC = helper.UserDataContext.WidgetSettings.Single(ws => ws.ID == widgetC.ID);

        resultA.SmY.Should().Be(0);
        resultA.SmH.Should().Be(widgetA.LgH);

        resultB.SmY.Should().Be(resultA.SmY + resultA.SmH);
        resultB.SmH.Should().Be(widgetB.LgH);

        resultC.SmY.Should().Be(resultB.SmY + resultB.SmH);
        resultC.SmH.Should().Be(widgetC.LgH);
    }
    #endregion
}
