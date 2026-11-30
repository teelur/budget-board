namespace BudgetBoard.Database.Models;

public sealed class ConsumedExternalProvisioningNonce
{
    public required string NonceHash { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }
}
