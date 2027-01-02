namespace BudgetBoard.Service.Models;

public interface ITransactionImportRequest
{
    public IEnumerable<TransactionImport> Transactions { get; }
    public IEnumerable<AccountNameToIDKeyValuePair> AccountNameToIDMap { get; }
}
