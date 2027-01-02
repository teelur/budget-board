using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Resources;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests.Helpers;

[Collection("IntegrationTests")]
public class OutboundTargetAllowlistTests
{
    [Theory]
    [InlineData(null, true, false, "")]
    [InlineData("*", false, true, "*")]
    [InlineData("10.0.0.5, example.com", false, false, "10.0.0.5/32, example.com")]
    public void Parse_DescribesWhatIsAllowed(
        string? value,
        bool isEmpty,
        bool allowsAll,
        string description
    )
    {
        var allowlist = OutboundTargetAllowlist.Parse(
            value,
            TestHelper.CreateMockLocalizer<ResponseStrings>()
        );

        allowlist.IsEmpty.Should().Be(isEmpty);
        allowlist.AllowsAll.Should().Be(allowsAll);
        allowlist.ToString().Should().Be(description);
    }
}
