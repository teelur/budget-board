namespace BudgetBoard.Service.Models;

public class TrainAutoCategorizerRequest() : ITrainAutoCategorizerRequest
{
    public DateOnly? StartDate { get; set; } = null;
    public DateOnly? EndDate { get; set; } = null;
}
