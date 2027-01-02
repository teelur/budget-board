namespace BudgetBoard.Service.Models;

/// <summary>
/// The state of one expected payment of a recurring rule.
/// </summary>
public enum RecurringPaymentStatus
{
    /// <summary>
    /// The payment is not due yet.
    /// </summary>
    Upcoming,

    /// <summary>
    /// The due date was reached and the payment can still arrive on time.
    /// </summary>
    Due,

    /// <summary>
    /// The payment did not arrive around its due date.
    /// </summary>
    Late,

    /// <summary>
    /// A transaction is linked to the payment.
    /// </summary>
    Paid,

    /// <summary>
    /// The user does not expect the payment to happen.
    /// </summary>
    Skipped,

    /// <summary>
    /// The payment never arrived and the next one is already due.
    /// </summary>
    Missed,
}
