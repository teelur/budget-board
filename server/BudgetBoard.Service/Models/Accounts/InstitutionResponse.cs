using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class InstitutionResponse : IInstitutionResponse
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public int Index { get; set; } = 0;
    public DateTime? Deleted { get; set; } = null;
    public Guid UserID { get; set; } = Guid.NewGuid();
    public IEnumerable<IAccountResponse> Accounts { get; set; } = [];

    public InstitutionResponse(Institution institution, DateOnly asOfDate)
    {
        ID = institution.ID;
        Name = institution.Name;
        Index = institution.Index;
        Deleted = institution.Deleted;
        UserID = institution.UserID;
        Accounts = institution.Accounts.Select(a => new AccountResponse(a, asOfDate));
    }
}
