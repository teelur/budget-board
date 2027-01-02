namespace BudgetBoard.Service.Models;

public interface IInstitutionUpdateRequest
{
    Guid ID { get; }
    string Name { get; }
}
