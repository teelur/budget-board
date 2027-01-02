namespace BudgetBoard.Service.Models;

public interface IInstitutionIndexRequest
{
    Guid ID { get; }
    int Index { get; }
}
