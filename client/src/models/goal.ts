import { IAccountResponse } from "./account";

export interface IGoalCreateRequest {
  name: string;
  completeDate: string | null;
  amount: number;
  applyExistingBalanceTowardsGoal: boolean;
  monthlyContribution: number | null;
  accountIds: string[];
  payoffStrategy?: PayoffStrategy | null;
  categoryName: string | null;
}

export interface IGoalUpdateRequest {
  id: string;
  name?: string;
  completeDate?: string | null;
  amount?: number;
  monthlyContribution?: number | null;
  payoffStrategy?: PayoffStrategy | null;
  accountIds?: string[];
}

export interface IGoalResponse {
  id: string;
  name: string;
  completeDate: string;
  isCompleteDateEditable: boolean;
  amount: number;
  initialAmount: number;
  monthlyContribution: number;
  isMonthlyContributionEditable: boolean;
  monthlyContributionProgress: number;
  interestRate: number | null;
  completed: Date | null;
  percentComplete: number;
  currentAmount: number;
  accounts: IAccountResponse[];
  categoryID: string | null;
  category: string | null;
  userID: string;
  payoffStrategy: PayoffStrategy | null;
  forecast: IGoalForecastResponse | null;
}

export enum PayoffStrategy {
  Snowball = "snowball",
  Avalanche = "avalanche",
}

export enum ForecastStatus {
  Reached = "reached",
  NeverReached = "never_reached",
}

export interface IGoalPayoffDebtResponse {
  accountID: string;
  name: string;
  balance: number;
  interestRate: number;
  usualPayment: number | null;
  payoffDate: string | null;
}

export interface IGoalForecastBalanceResponse {
  date: string;
  balance: number;
}

export interface IGoalForecastResponse {
  status: ForecastStatus;
  monthlyContribution: number;
  usualMonthlyContribution: number | null;
  isRough: boolean;
  months: number;
  completionDate: string | null;
  totalInterest: number;
  otherStrategyTotalInterest: number | null;
  debts: IGoalPayoffDebtResponse[];
  balances: IGoalForecastBalanceResponse[];
}

export enum GoalType {
  None = "",
  SaveGoal = "saveGoal",
  PayGoal = "payGoal",
}

export enum GoalCondition {
  TimedGoal = "timedGoal",
  MonthlyGoal = "monthlyGoal",
}

export enum GoalTarget {
  TargetBalanceGoal = "targetBalanceGoal",
  TargetAmountGoal = "targetAmountGoal",
}
