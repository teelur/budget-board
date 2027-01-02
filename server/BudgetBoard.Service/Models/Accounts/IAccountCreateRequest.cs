namespace BudgetBoard.Service.Models;

public interface IAccountCreateRequest
{
    public string Name { get; }
    public Guid InstitutionID { get; }
}
