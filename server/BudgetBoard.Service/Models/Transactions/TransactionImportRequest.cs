namespace BudgetBoard.Service.Models;

public class TransactionImportRequest : ITransactionImportRequest
{
    public IEnumerable<TransactionImport> Transactions { get; set; } = [];
    public IEnumerable<AccountNameToIDKeyValuePair> AccountNameToIDMap { get; set; } = [];
}
