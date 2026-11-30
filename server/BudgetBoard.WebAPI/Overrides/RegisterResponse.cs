namespace BudgetBoard.Overrides
{
    public sealed class RegisterResponse
    {
        public bool EmailConfirmationRequired { get; init; }
        public bool EmailConfirmationSent { get; set; }
    }
}
