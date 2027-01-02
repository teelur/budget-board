namespace BudgetBoard.Database.Models;

/// <summary>
/// Marks an enum whose text form is its member names in lower case.
/// </summary>
[AttributeUsage(AttributeTargets.Enum)]
public sealed class LowercaseTextAttribute : Attribute;
