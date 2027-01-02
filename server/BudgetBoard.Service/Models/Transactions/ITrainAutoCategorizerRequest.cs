namespace BudgetBoard.Service.Models;

public interface ITrainAutoCategorizerRequest
{
    DateOnly? StartDate { get; }
    DateOnly? EndDate { get; }
}
