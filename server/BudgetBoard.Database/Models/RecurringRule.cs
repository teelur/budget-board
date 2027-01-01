namespace BudgetBoard.Database.Models;

public class RecurringRule
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; }

    public required Guid AccountID { get; set; }

    public Account? Account { get; set; }

    public string? MerchantName { get; set; }

    public string? Category { get; set; }

    public string? Subcategory { get; set; }

    /// <summary>
    /// JSON definition of how often the rule repeats.
    /// </summary>
    public string Cadence { get; set; } = "{\"version\":1,\"unit\":\"Month\",\"interval\":1}";

    public required DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public bool IsActive { get; set; } = true;

    public RecurringAmountMode AmountMode { get; set; } = RecurringAmountMode.Fixed;

    public decimal Amount { get; set; }

    /// <summary>
    /// How many days after its due date a payment is still on time, or null to use the usual number
    /// for the cadence.
    /// </summary>
    public int? GracePeriodDays { get; set; }

    public ICollection<Transaction> Transactions { get; set; } = [];

    /// <summary>
    /// Transactions the user does not want associated with the recurring rule.
    /// </summary>
    public ICollection<RecurringRuleExclusion> Exclusions { get; set; } = [];

    /// <summary>
    /// Due dates on which the user does not expect a payment.
    /// </summary>
    public ICollection<RecurringRuleSkip> Skips { get; set; } = [];
}
