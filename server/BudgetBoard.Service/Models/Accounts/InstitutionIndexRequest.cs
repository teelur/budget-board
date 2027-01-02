namespace BudgetBoard.Service.Models;

public class InstitutionIndexRequest : IInstitutionIndexRequest
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public int Index { get; set; } = 0;
}
