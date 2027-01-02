namespace BudgetBoard.Service.Models;

public class TrainAutoCategorizerResponse : ITrainAutoCategorizerResponse
{
    public bool Success { get; set; } = true;
    public string Error { get; set; } = string.Empty;
}
