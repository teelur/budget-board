using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Jobs;
using BudgetBoard.WebAPI.Resources;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Quartz;

namespace BudgetBoard.IntegrationTests;

public class SyncBackgroundJobTests
{
    [Fact]
    public async Task Execute_WhenUserIsDisabled_SkipsSync()
    {
        var helper = new TestHelper();
        var disabledUser = helper.demoUser;
        disabledUser.IsDisabled = true;
        var enabledUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "enabled" };
        helper.UserDataContext.Users.Add(enabledUser);
        await helper.UserDataContext.SaveChangesAsync();

        var syncService = new Mock<ISyncService>();
        syncService
            .Setup(service => service.SyncAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Array.Empty<SyncError>());
        var job = new SyncBackgroundJob(
            NullLogger<SyncBackgroundJob>.Instance,
            helper.UserDataContext,
            syncService.Object,
            TestHelper.CreateMockLocalizer<ApiLogStrings>()
        );

        await job.Execute(Mock.Of<IJobExecutionContext>(), CancellationToken.None);

        syncService.Verify(service => service.SyncAsync(enabledUser.Id), Times.Once);
        syncService.Verify(service => service.SyncAsync(disabledUser.Id), Times.Never);
    }
}
