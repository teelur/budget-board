using BudgetBoard.Database.Models;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class EnumTextTests
{
    // These strings are stored in the database and returned by the API, so changing one needs a
    // migration.
    [Fact]
    public void Text_ShouldMatchTheStoredValues()
    {
        AssertText<AccountSource>("Manual", "SimpleFIN", "LunchFlow");
        AssertText<TransactionSource>("Manual", "SimpleFIN", "LunchFlow");
        AssertText<AccountTypeClassification>("asset", "liability");
        AssertText<GoalPayoffStrategy>("snowball", "avalanche");
        AssertText<TransactionImportJobStatus>(
            "Pending",
            "Running",
            "Completed",
            "CompletedWithErrors",
            "Failed",
            "Cancelled"
        );
        AssertText<NotificationDestinationProvider>("webhook", "ntfy", "discord");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("simplefin")]
    [InlineData("SIMPLEFIN")]
    [InlineData(" SimpleFIN")]
    [InlineData("Plaid")]
    [InlineData("1")]
    public void TryParse_WhenTextIsNotExact_ShouldReturnFalse(string? text)
    {
        EnumText<TransactionSource>.TryParse(text, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("Asset")]
    [InlineData("unknown")]
    public void Parse_WhenTextIsNotExact_ShouldThrow(string text)
    {
        var act = () => EnumText<AccountTypeClassification>.Parse(text);

        act.Should().Throw<KeyNotFoundException>();
    }

    private static void AssertText<TEnum>(params string[] expected)
        where TEnum : struct, Enum
    {
        var values = Enum.GetValues<TEnum>();

        values.Select(EnumText<TEnum>.From).Should().Equal(expected);
        expected.Select(EnumText<TEnum>.Parse).Should().Equal(values);
        EnumText<TEnum>.All.Should().BeEquivalentTo(expected);
        foreach (var text in expected)
        {
            EnumText<TEnum>.TryParse(text, out var value).Should().BeTrue();
            EnumText<TEnum>.From(value).Should().Be(text);
        }
    }
}
