using BudgetBoard.Database.Models;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class DatabaseRelationshipTests
{
    [Fact]
    public async Task Include_ShouldLoadTheOwningUser()
    {
        // Arrange
        var helper = new TestHelper();
        var context = helper.UserDataContext;
        var userId = helper.demoUser.Id;

        context.Add(
            new AppUpdateNotificationState
            {
                UserID = userId,
                Channel = "release",
                LatestVersion = "1.0.0",
            }
        );
        context.Add(new AutoCategorizerModel { UserID = userId, Data = [1] });
        context.Add(new DisabledInboxEvent { UserID = userId, EventType = "sync_failed" });
        context.Add(
            new InboxNotification
            {
                UserID = userId,
                Type = "sync_failed",
                Message = "Sync failed",
            }
        );
        context.Add(
            new NotificationDestination
            {
                UserID = userId,
                Name = "webhook",
                Configuration = "{}",
                EventTypes = "[]",
            }
        );
        context.Add(
            new Tag
            {
                UserID = userId,
                Value = "Work",
                NormalizedValue = "work",
            }
        );
        context.Add(
            new TransactionImportJob
            {
                UserID = userId,
                Status = TransactionImportJobStatus.Pending,
                Payload = "[]",
            }
        );
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        // Act
        var state = await context
            .Set<AppUpdateNotificationState>()
            .Include(e => e.User)
            .SingleAsync();
        var model = await context.AutoCategorizerModels.Include(e => e.User).SingleAsync();
        var disabled = await context.Set<DisabledInboxEvent>().Include(e => e.User).SingleAsync();
        var notification = await context
            .Set<InboxNotification>()
            .Include(e => e.User)
            .SingleAsync();
        var destination = await context.NotificationDestinations.Include(e => e.User).SingleAsync();
        var tag = await context.Tags.Include(e => e.User).SingleAsync();
        var job = await context.TransactionImportJobs.Include(e => e.User).SingleAsync();

        // Assert
        new[]
        {
            state.User,
            model.User,
            disabled.User,
            notification.User,
            destination.User,
            tag.User,
            job.User,
        }
            .Should()
            .AllSatisfy(user => user!.Id.Should().Be(userId));
        state.UserID.Should().Be(userId);
        state.Channel.Should().Be("release");
        state.LatestVersion.Should().Be("1.0.0");
    }

    [Fact]
    public async Task Include_ShouldLoadTheRecurringRuleRelationships()
    {
        // Arrange
        var helper = new TestHelper();
        var context = helper.UserDataContext;
        var institution = new Institution { Name = "Bank", UserID = helper.demoUser.Id };
        var account = new Account
        {
            Name = "Checking",
            UserID = helper.demoUser.Id,
            InstitutionID = institution.ID,
        };
        var transaction = new Transaction
        {
            Amount = 1,
            Date = new DateOnly(2026, 1, 1),
            Source = TransactionSource.Manual,
            AccountID = account.ID,
        };
        var rule = new RecurringRule
        {
            UserID = helper.demoUser.Id,
            AccountID = account.ID,
            StartDate = new DateOnly(2026, 1, 1),
        };
        context.AddRange(institution, account, transaction, rule);
        context.Add(
            new RecurringRuleExclusion { RecurringRuleID = rule.ID, TransactionID = transaction.ID }
        );
        context.Add(
            new RecurringRuleSkip { RecurringRuleID = rule.ID, DueDate = new DateOnly(2026, 2, 1) }
        );
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        // Act
        var loadedRule = await context.Set<RecurringRule>().Include(e => e.User).SingleAsync();
        var exclusion = await context
            .Set<RecurringRuleExclusion>()
            .Include(e => e.RecurringRule)
            .Include(e => e.Transaction)
            .SingleAsync();
        var skip = await context
            .Set<RecurringRuleSkip>()
            .Include(e => e.RecurringRule)
            .SingleAsync();

        // Assert
        loadedRule.User!.Id.Should().Be(helper.demoUser.Id);
        exclusion.RecurringRule!.ID.Should().Be(rule.ID);
        exclusion.Transaction!.ID.Should().Be(transaction.ID);
        skip.RecurringRule!.ID.Should().Be(rule.ID);
    }
}
