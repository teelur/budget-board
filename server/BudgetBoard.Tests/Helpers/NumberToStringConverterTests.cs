using System.Text.Json;
using BudgetBoard.Service.Helpers;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests.Helpers;

[Collection("IntegrationTests")]
public class NumberToStringConverterTests
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new NumberToStringConverter() },
    };

    [Theory]
    [InlineData("42", "42")]
    [InlineData("\"abc\"", "abc")]
    public void Read_AcceptsNumbersAndText(string json, string expected)
    {
        JsonSerializer.Deserialize<string>(json, Options).Should().Be(expected);
    }

    [Fact]
    public void Write_WritesText()
    {
        JsonSerializer.Serialize("42", Options).Should().Be("\"42\"");
    }
}
