namespace BudgetBoard.Service.Models;

public class InstitutionUpdateRequest : IInstitutionUpdateRequest
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
}
