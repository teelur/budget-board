using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service;

public partial class TransactionCategoryService
{
    private static void UpdateRulesUsingCategory(
        string oldValue,
        string newValue,
        IEnumerable<AutomaticRule> rules
    )
    {
        foreach (var rule in rules)
        {
            UpdateRuleActionsUsingCategory(oldValue, newValue, rule.Actions);

            foreach (var condition in rule.Conditions.Where(c => IsUsingCategory(c, oldValue)))
            {
                condition.Value = newValue;
            }
        }
    }

    private static void UpdateRuleActionsUsingCategory(
        string oldValue,
        string? newValue,
        IEnumerable<RuleAction> actions
    )
    {
        foreach (var action in actions.Where(a => IsUsingCategory(a, oldValue)))
        {
            action.Value = newValue ?? string.Empty;
        }
    }

    /// <summary>
    /// Removes every rule with a condition on a category that no longer exists. Emptying or dropping
    /// the condition instead would make the rule match transactions that it was not written for.
    /// </summary>
    private static void RemoveRulesWithConditionsOnCategory(
        string value,
        ICollection<AutomaticRule> rules
    )
    {
        var toRemove = rules.Where(r => r.Conditions.Any(c => IsUsingCategory(c, value))).ToList();
        foreach (var rule in toRemove)
        {
            rules.Remove(rule);
        }
    }

    /// <summary>
    /// Points "is not" conditions on a merged category at its parent, which only narrows what they
    /// match. An "is" condition is left alone, as the parent would match more than the category did.
    /// </summary>
    private static void MoveRuleExclusionsToParent(
        string value,
        string parent,
        IEnumerable<AutomaticRule> rules
    )
    {
        var exclusions = rules
            .SelectMany(r => r.Conditions)
            .Where(c =>
                IsUsingCategory(c, value)
                && c.Operator.Equals(
                    AutomaticRuleConstants.ConditionalOperators.IsNot,
                    StringComparison.OrdinalIgnoreCase
                )
            );
        foreach (var condition in exclusions)
        {
            condition.Value = parent;
        }
    }

    private static bool IsUsingCategory(RuleParameterBase parameter, string value) =>
        parameter.Field.Equals(
            AutomaticRuleConstants.TransactionFields.Category,
            StringComparison.OrdinalIgnoreCase
        ) && parameter.Value.Equals(value, StringComparison.OrdinalIgnoreCase);
}
