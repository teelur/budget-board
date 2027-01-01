namespace BudgetBoard.Database.Models;

/// <summary>
/// Base class for rule parameters, used for both conditions and actions.
/// </summary>
public abstract class RuleParameterBase
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required string Field { get; set; }

    public required string Operator { get; set; }

    public required string Value { get; set; }

    public required Guid RuleID { get; set; }

    public AutomaticRule? Rule { get; set; } = null;
}
