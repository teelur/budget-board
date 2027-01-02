namespace BudgetBoard.Service.Models;

/// <param name="Updates">Updates for the transactions that received a category.</param>
/// <param name="UncategorizedCount">The number of uncategorized transactions considered.</param>
public record AutoCategorizerPredictions(
    IReadOnlyList<ITransactionUpdateRequest> Updates,
    int UncategorizedCount
);
