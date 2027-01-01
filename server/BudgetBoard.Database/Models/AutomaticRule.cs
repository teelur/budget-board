namespace BudgetBoard.Database.Models;

public class AutomaticRule
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public ICollection<RuleCondition> Conditions { get; set; } = [];

    public ICollection<RuleAction> Actions { get; set; } = [];

    public ApplicationUser? User { get; set; } = null;

    public required Guid UserID { get; set; }
}
