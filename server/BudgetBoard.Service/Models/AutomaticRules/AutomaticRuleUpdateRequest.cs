namespace BudgetBoard.Service.Models;

public class AutomaticRuleUpdateRequest() : IAutomaticRuleUpdateRequest
{
    public required Guid ID { get; set; }
    public ICollection<RuleParameterUpdateRequest> Conditions { get; set; } = [];
    public ICollection<RuleParameterUpdateRequest> Actions { get; set; } = [];
}
