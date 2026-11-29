namespace BudgetBoard.Overrides
{
    public sealed class IsAuthenticatedResponse
    {
        public bool IsAuthenticated { get; init; }
        public bool EmailRecoveryEnabled { get; init; }
    }
}
