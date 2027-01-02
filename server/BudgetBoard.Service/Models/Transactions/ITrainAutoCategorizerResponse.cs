namespace BudgetBoard.Service.Models;

public interface ITrainAutoCategorizerResponse
{
    bool Success { get; }
    string Error { get; }
}
