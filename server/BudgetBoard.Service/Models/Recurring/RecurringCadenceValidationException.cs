namespace BudgetBoard.Service.Models;

public sealed class RecurringCadenceValidationException : Exception
{
    public RecurringCadenceValidationException(string message)
        : base(message) { }

    public RecurringCadenceValidationException(string message, Exception innerException)
        : base(message, innerException) { }
}
