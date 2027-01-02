using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.IntegrationTests;

public class SoftDeleteExtensionsTests
{
    [Fact]
    public void NotDeleted_InAQuery_ShouldFilterInTheDatabase()
    {
        // Building the SQL needs the provider, but no server.
        using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>().UseNpgsql("Host=localhost").Options
        );

        var sql = context.Transactions.NotDeleted().ToQueryString();

        sql.Should().Contain("\"Deleted\" IS NULL");
    }

    [Fact]
    public void IsDeleted_ShouldFollowTheDeletedDate()
    {
        new Asset { Name = "Car", UserID = Guid.NewGuid() }
            .IsDeleted()
            .Should()
            .BeFalse();
        new Asset
        {
            Name = "Car",
            UserID = Guid.NewGuid(),
            Deleted = DateTime.UnixEpoch,
        }
            .IsDeleted()
            .Should()
            .BeTrue();
    }
}
