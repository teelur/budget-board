namespace BudgetBoard.Service.Models;

public class InstitutionCreateRequest : IInstitutionCreateRequest
{
    public string Name { get; set; } = string.Empty;
}
