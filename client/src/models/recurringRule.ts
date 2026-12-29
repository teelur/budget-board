export const RecurringCadenceUnits = {
  Day: "Day",
  Week: "Week",
  Month: "Month",
  Year: "Year",
} as const;

export type RecurringCadenceUnit =
  (typeof RecurringCadenceUnits)[keyof typeof RecurringCadenceUnits];

export const RecurringCadenceModes = {
  Interval: "Interval",
  PerUnit: "PerUnit",
} as const;

export type RecurringCadenceMode =
  (typeof RecurringCadenceModes)[keyof typeof RecurringCadenceModes];

export interface IRecurringCadence {
  version: number;
  unit: RecurringCadenceUnit;
  interval: number;
  mode?: RecurringCadenceMode;
  unsupported?: boolean;
}

export type RecurringCadence = IRecurringCadence;

export const defaultRecurringCadence: IRecurringCadence = {
  version: 1,
  unit: RecurringCadenceUnits.Month,
  interval: 1,
};

export const RecurringAmountModes = {
  Fixed: "Fixed",
  Automatic: "Automatic",
} as const;

export type RecurringAmountMode =
  (typeof RecurringAmountModes)[keyof typeof RecurringAmountModes];

export interface IRecurringRuleCreateRequest {
  accountID: string;
  transactionIDs?: string[];
  merchantName: string | null;
  category: string | null;
  subcategory: string | null;
  cadence: IRecurringCadence;
  startDate: string;
  endDate: string | null;
  isActive: boolean;
  amountMode: RecurringAmountMode;
  amount: number;
  /** Days after the due date a payment is still on time, or null for the usual number. */
  gracePeriodDays: number | null;
}

export interface IRecurringRuleUpdateRequest extends IRecurringRuleCreateRequest {
  id: string;
}

export interface IRecurringRulePreviewRequest extends IRecurringRuleCreateRequest {
  /** The rule being edited, or null for a new rule. */
  id: string | null;
}

/** Both ends keep the sign of the payments. */
export interface IRecurringAmountRange {
  /** The end closest to zero. */
  smallestAmount: number;
  /** The end furthest from zero. */
  largestAmount: number;
  /** Whether the range comes from linked payments, not a rough guess. */
  isRangeFromHistory: boolean;
}

export const RecurringPaymentStatuses = {
  Upcoming: "Upcoming",
  Due: "Due",
  Late: "Late",
  Paid: "Paid",
  Skipped: "Skipped",
  Missed: "Missed",
} as const;

export type RecurringPaymentStatus =
  (typeof RecurringPaymentStatuses)[keyof typeof RecurringPaymentStatuses];

export interface IRecurringPayment {
  dueDate: string;
  status: RecurringPaymentStatus;
  /** Whether an unpaid payment has a clear match that is not linked yet. */
  hasUnlinkedMatch: boolean;
}

/** A payment due in a month, or still open from the month before. */
export interface IRecurringMonthPayment
  extends IRecurringPayment, IRecurringAmountRange {
  ruleID: string;
  /** The last day a due payment is on time, if its rule has a grace period. */
  gracePeriodEndDate: string | null;
  /** When the payment was made, or null while it is unpaid. */
  paidDate: string | null;
  /** The amount paid, or an estimate while the payment is unpaid. */
  amount: number;
  merchantName: string | null;
  accountName: string;
  /** Whether this is a transfer, or is otherwise left out of budgets. */
  isOutsideBudgets: boolean;
}

export interface IRecurringRuleTransaction {
  id: string;
  date: string;
  amount: number;
  merchantName: string | null;
}

export interface IRecurringRuleResponse
  extends IRecurringRuleCreateRequest, IRecurringAmountRange {
  id: string;
  accountName: string;
  matchedTransactionCount: number;
  nextOccurrenceDate: string | null;
  /** The latest payments and the next one, oldest first. */
  payments: IRecurringPayment[];
  estimatedAmount: number;
  /** The latest payment, if it differs from a fixed amount. */
  changedAmount: number | null;
}

export const RecurringMatchReasons = {
  Clear: "Clear",
  DifferentDate: "DifferentDate",
  UnusualAmount: "UnusualAmount",
  SimilarMerchant: "SimilarMerchant",
  AnyMerchant: "AnyMerchant",
  Ambiguous: "Ambiguous",
} as const;

export type RecurringMatchReason =
  (typeof RecurringMatchReasons)[keyof typeof RecurringMatchReasons];

export interface IRecurringRuleMatch {
  transactionID: string;
  date: string;
  dueDate: string;
  amount: number;
  merchantName: string | null;
  isClearMatch: boolean;
  reason: RecurringMatchReason;
}

export interface IRecurringRulePreviewResponse extends IRecurringAmountRange {
  /** Unlinked past transactions, newest first. Saving a new rule links the clear ones. */
  matches: IRecurringRuleMatch[];
  estimatedAmount: number;
}

export interface IRecurringForecastOccurrence extends IRecurringAmountRange {
  ruleID: string;
  /** The due date. */
  date: string;
  /** The day the amount counts toward: the due date, or today once that has passed. */
  expectedDate: string;
  status: RecurringPaymentStatus;
  amount: number;
  merchantName: string | null;
  accountID: string;
  accountName: string;
  category: string | null;
  subcategory: string | null;
}
