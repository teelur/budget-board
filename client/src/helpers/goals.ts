import { IGoalResponse } from "~/models/goal";
import { ITransaction } from "~/models/transaction";

/**
 * Determines the target amount for a financial goal based on the specified amount and initial amount.
 *
 * If the initial amount is less than zero, it indicates a debt goal,
 * and the target amount becomes the absolute value of that negative initial amount (representing debt payoff).
 * Otherwise, it simply uses the passed-in amount.
 *
 * @param {number} amount - The user-defined goal amount.
 * @param {number} initialAmount - The initial balance or debt amount.
 * @returns {number} The target amount for the goal.
 */
export const getGoalTargetAmount = (
  amount: number,
  initialAmount: number,
): number => {
  if (initialAmount < 0) {
    return Math.abs(initialAmount);
  }
  return amount;
};

/**
 * Amount saved towards a goal. Goals with a category use the amount calculated
 * by the server from the category's transactions; other goals use the account
 * balance minus the balance when the goal was created.
 *
 * @param {IGoalResponse} goal - The goal to evaluate.
 * @param {number} accountsTotalBalance - The summed balance of the goal's accounts.
 * @returns {number} The amount counted towards the goal.
 */
export const getGoalCurrentAmount = (
  goal: IGoalResponse,
  accountsTotalBalance: number,
): number =>
  goal.categoryID
    ? goal.currentAmount
    : accountsTotalBalance - goal.initialAmount;

/**
 * Summarizes transactions for a specific goal in a given month.
 *
 * The function filters the provided transactions to include only those belonging
 * to accounts associated with the specified goal, then sums up their amounts.
 *
 * @param {IGoalResponse} goal - The goal object containing the list of associated accounts.
 * @param {ITransaction[]} transactionsForMonth - Transactions to evaluate for the given month.
 * @returns {number} The total sum of transaction amounts matching the goal's accounts.
 */
export const sumTransactionsForGoalForMonth = (
  goal: IGoalResponse,
  transactionsForMonth: ITransaction[],
): number =>
  transactionsForMonth
    .filter((t) => goal.accounts.some((a) => a.id === t.accountID))
    .reduce((n, { amount }) => n + amount, 0);

/**
 * Gets the completion date and monthly payment to show for a goal.
 *
 * A forecast includes interest, so it is preferred over the goal's own
 * estimates. Values the user set themselves are always kept.
 *
 * @param {IGoalResponse} goal - The goal to show.
 * @returns The date, which is null if there is none, and the payment.
 */
export const getGoalProjection = (
  goal: IGoalResponse,
): { completeDate: Date | string | null; monthlyPayment: number } => {
  const forecast = goal.forecast;
  // The server sends the Unix epoch when it has no date to estimate.
  const estimatedDate =
    goal.completeDate === "1970-01-01" ? null : goal.completeDate;

  return {
    completeDate:
      goal.isCompleteDateEditable || !forecast
        ? estimatedDate
        : forecast.completionDate,
    monthlyPayment:
      goal.isMonthlyContributionEditable || !forecast
        ? goal.monthlyContribution
        : forecast.monthlyContribution,
  };
};
