namespace BudgetBoard.Service.Models;

public class RecurringRulePreviewResponse
{
    /// <summary>
    /// Unlinked past transactions that match, or might match, newest first. Saving a new rule links
    /// the clear ones.
    /// </summary>
    public IReadOnlyList<RecurringRuleMatchResponse> Matches { get; set; } = [];
    public decimal EstimatedAmount { get; set; }
    public decimal SmallestAmount { get; set; }
    public decimal LargestAmount { get; set; }
    public bool IsRangeFromHistory { get; set; }
}
