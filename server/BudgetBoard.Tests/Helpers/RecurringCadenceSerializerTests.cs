using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests.Helpers;

[Collection("IntegrationTests")]
public class RecurringCadenceSerializerTests
{
    [Theory]
    [InlineData("")]
    [InlineData("null")]
    public void Deserialize_WhenThereIsNoCadence_ReportsItIsRequired(string cadence)
    {
        var deserialize = () =>
            RecurringCadenceSerializer.Deserialize(
                cadence,
                TestHelper.CreateMockLocalizer<ResponseStrings>()
            );

        deserialize
            .Should()
            .Throw<RecurringCadenceValidationException>()
            .WithMessage("RecurringCadenceRequiredError");
    }
}
