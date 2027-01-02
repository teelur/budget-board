namespace BudgetBoard.Service.Models;

public interface IInstitutionResponse
{
    Guid ID { get; }
    string Name { get; }
    DateTime? Deleted { get; }
    int Index { get; }
    Guid UserID { get; }
    IEnumerable<IAccountResponse> Accounts { get; }
}
