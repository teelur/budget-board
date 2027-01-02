using BudgetBoard.Database.Helpers;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class StringSanitizationInterceptorContextTests
{
    [Fact]
    public void SavingChanges_WhenThereIsNoContext_ShouldLeaveTheResultAlone()
    {
        var interceptor = new StringSanitizationInterceptor();
        // EF Core only needs the context here, which is the part that may be missing.
        var eventData = new DbContextEventData(null!, null!, null);

        var result = interceptor.SavingChanges(eventData, default);

        result.HasResult.Should().BeFalse();
    }
}
