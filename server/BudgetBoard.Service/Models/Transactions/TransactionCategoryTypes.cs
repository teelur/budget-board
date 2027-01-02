namespace BudgetBoard.Service.Models;

public struct TransactionCategoryTypes
{
    public const string Expense = "expense";
    public const string Income = "income";
    public static readonly IEnumerable<string> AllTypes = [Expense, Income];
}
