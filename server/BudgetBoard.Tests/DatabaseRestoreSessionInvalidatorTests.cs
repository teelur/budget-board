using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.IntegrationTests;

public class DatabaseRestoreSessionInvalidatorTests
{
    [Fact]
    public async Task InvalidateAllAsync_RotatesEveryUserSecurityStamp()
    {
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var userDataContext = new UserDataContext(options);
        var users = new[]
        {
            new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "first",
                SecurityStamp = "first-session",
            },
            new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "second",
                SecurityStamp = "second-session",
            },
        };
        userDataContext.Users.AddRange(users);
        await userDataContext.SaveChangesAsync();

        await new DatabaseRestoreSessionInvalidator(userDataContext).InvalidateAllAsync(
            CancellationToken.None
        );

        var updatedUsers = await userDataContext.Users
            .AsNoTracking()
            .Select(user => new { user.Id, user.SecurityStamp })
            .ToListAsync();
        updatedUsers.Should().HaveCount(users.Length);
        updatedUsers.Select(user => user.SecurityStamp)
            .Should()
            .OnlyHaveUniqueItems()
            .And.NotContain("first-session")
            .And.NotContain("second-session");
    }

    [Fact]
    public async Task InvalidateAllAsync_WithRelationalConcurrencyTokens_RotatesEveryUser()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(connection)
            .Options;
        await using var userDataContext = new UserDataContext(options);
        await userDataContext.Database.EnsureCreatedAsync();
        var users = new[]
        {
            new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "first",
                SecurityStamp = "first-session",
                ConcurrencyStamp = "first-concurrency",
            },
            new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "second",
                SecurityStamp = "second-session",
                ConcurrencyStamp = "second-concurrency",
            },
        };
        userDataContext.Users.AddRange(users);
        await userDataContext.SaveChangesAsync();
        userDataContext.ChangeTracker.Clear();

        await new DatabaseRestoreSessionInvalidator(userDataContext).InvalidateAllAsync(
            CancellationToken.None
        );

        var updatedUsers = await userDataContext.Users
            .AsNoTracking()
            .Select(user => new { user.SecurityStamp, user.ConcurrencyStamp })
            .ToListAsync();
        updatedUsers.Should().HaveCount(users.Length);
        updatedUsers.Select(user => user.SecurityStamp)
            .Should()
            .OnlyHaveUniqueItems()
            .And.NotContain("first-session")
            .And.NotContain("second-session");
        updatedUsers.Select(user => user.ConcurrencyStamp)
            .Should()
            .OnlyHaveUniqueItems()
            .And.NotContain("first-concurrency")
            .And.NotContain("second-concurrency");
    }
}
