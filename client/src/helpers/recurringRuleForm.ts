import dayjs, { Dayjs } from "dayjs";
import {
  defaultRecurringCadence,
  IRecurringCadence,
  RecurringAmountMode,
  RecurringAmountModes,
  RecurringCadenceModes,
  RecurringCadenceUnits,
} from "~/models/recurringRule";
import { ITransaction } from "~/models/transaction";
import {
  createRecurringCadence,
  getUpcomingRecurringDates,
} from "./recurringRules";

const DATE_FORMAT = "YYYY-MM-DD";

export const RecurringSchedules = {
  Weekly: "Weekly",
  EveryTwoWeeks: "EveryTwoWeeks",
  TwiceAMonth: "TwiceAMonth",
  Monthly: "Monthly",
  Quarterly: "Quarterly",
  Yearly: "Yearly",
  Custom: "Custom",
} as const;

export type RecurringSchedule =
  (typeof RecurringSchedules)[keyof typeof RecurringSchedules];

export const recurringScheduleCadences: Record<
  Exclude<RecurringSchedule, "Custom">,
  IRecurringCadence
> = {
  Weekly: createRecurringCadence(RecurringCadenceUnits.Week, 1),
  EveryTwoWeeks: createRecurringCadence(RecurringCadenceUnits.Week, 2),
  TwiceAMonth: createRecurringCadence(
    RecurringCadenceUnits.Month,
    2,
    RecurringCadenceModes.PerUnit,
  ),
  Monthly: createRecurringCadence(RecurringCadenceUnits.Month, 1),
  Quarterly: createRecurringCadence(RecurringCadenceUnits.Month, 3),
  Yearly: createRecurringCadence(RecurringCadenceUnits.Year, 1),
};

/** Gets the plain choice for a cadence, or Custom so that anything else is kept as it is. */
export const getRecurringSchedule = (
  cadence: IRecurringCadence,
): RecurringSchedule => {
  const match = Object.entries(recurringScheduleCadences).find(
    ([, candidate]) =>
      candidate.unit === cadence.unit &&
      candidate.interval === cadence.interval &&
      (candidate.mode ?? RecurringCadenceModes.Interval) ===
        (cadence.mode ?? RecurringCadenceModes.Interval),
  );
  return (match?.[0] as RecurringSchedule) ?? RecurringSchedules.Custom;
};

export const getNextRecurringDate = (
  cadence: IRecurringCadence,
  startDate: string,
  endDate: string | null,
  today: string,
): string | null =>
  getUpcomingRecurringDates(cadence, startDate, endDate, today, 1)[0] ?? null;

const UNIT_DAYS = { Day: 1, Week: 7, Month: 30, Year: 365 } as const;

// A small correction to the next date keeps the rule's past due dates. After a larger one they
// would no longer fit the past payments.
const MAXIMUM_SHIFT_DAYS = 5;

/**
 * Gets the start date that makes a rule due next on the chosen date.
 */
export const getStartDateForNextDate = (
  cadence: IRecurringCadence,
  startDate: string,
  nextDate: string,
  today: string,
): string => {
  // A rule that has not started has no past due dates to keep.
  if (startDate >= today) {
    return nextDate;
  }

  const isPerUnit = cadence.mode === RecurringCadenceModes.PerUnit;
  const step = isPerUnit ? 1 : cadence.interval;
  const gapDays = isPerUnit
    ? UNIT_DAYS[cadence.unit] / cadence.interval
    : UNIT_DAYS[cadence.unit] * cadence.interval;
  const maximumShift = Math.min(
    MAXIMUM_SHIFT_DAYS,
    Math.floor((gapDays - 1) / 2),
  );
  const unit = cadence.unit.toLowerCase() as "day" | "week" | "month" | "year";
  const start = dayjs(startDate);
  const next = dayjs(nextDate);
  const isDayKept = (candidate: Dayjs): boolean =>
    unit === "day" || unit === "week" || candidate.date() === next.date();
  const getShift = (candidate: Dayjs): number =>
    Math.abs(candidate.diff(start, "day", true));

  const steps = Math.round(next.diff(start, unit, true) / step);
  const shifted = [steps - 1, steps, steps + 1]
    .filter((count) => count >= 0)
    .map((count) => next.subtract(count * step, unit))
    .filter(
      (candidate) =>
        isDayKept(candidate) && Math.round(getShift(candidate)) <= maximumShift,
    )
    .sort((first, second) => getShift(first) - getShift(second))[0]
    ?.format(DATE_FORMAT);

  return shifted &&
    getNextRecurringDate(cadence, shifted, null, today) === nextDate
    ? shifted
    : nextDate;
};

// Banks put these before the merchant's name.
const PREFIX_WORDS = new Set([
  "ACH",
  "CHECKCARD",
  "DEBIT",
  "PAYPAL",
  "POS",
  "PURCHASE",
  "SQ",
  "TST",
]);

// Names made only of these say nothing about the merchant. The server matches such names as a
// whole, so they must be kept as they are. See RecurringMerchantMatcher.
const FILLER_WORDS = new Set([
  ...PREFIX_WORDS,
  "AUTOPAY",
  "BILL",
  "BILLPAY",
  "CARD",
  "CASH",
  "CHECK",
  "CHEQUE",
  "CO",
  "COM",
  "CORP",
  "CREDIT",
  "DEPOSIT",
  "EFT",
  "FROM",
  "HTTP",
  "HTTPS",
  "INC",
  "LLC",
  "LTD",
  "MASTERCARD",
  "ONLINE",
  "PAYMENT",
  "PMT",
  "RECURRING",
  "THE",
  "TO",
  "TRANSFER",
  "VENMO",
  "VISA",
  "WEB",
  "WITHDRAWAL",
  "WWW",
  "ZELLE",
]);

const getWordKey = (word: string): string =>
  word.replace(/[^\p{L}\p{N}]/gu, "").toUpperCase();

const isDistinctive = (word: string): boolean => {
  const key = getWordKey(word);
  return key.length > 0 && !/\d/.test(key) && !FILLER_WORDS.has(key);
};

const getMerchantWords = (merchantName: string): string[] => {
  const words = merchantName
    .replaceAll("*", " ")
    .split(/\s+/)
    .filter((word) => getWordKey(word).length > 0)
    // Reference, store and phone numbers.
    .filter((word) => (word.match(/\d/g) ?? []).length < 3);
  while (words.length > 1 && PREFIX_WORDS.has(getWordKey(words[0] ?? ""))) {
    words.shift();
  }
  return words;
};

/**
 * Gets a merchant name without the prefixes and reference numbers banks add, keeping only the
 * words that all the names share.
 */
export const getCleanMerchantName = (merchantNames: string[]): string => {
  const [firstName, ...otherNames] = merchantNames.filter(
    (name) => name.trim().length > 0,
  );
  if (firstName === undefined) {
    return "";
  }

  const first = getMerchantWords(firstName);
  const otherKeys = otherNames.map(
    (name) => new Set(getMerchantWords(name).map(getWordKey)),
  );
  const shared = first.filter((word) =>
    otherKeys.every((keys) => keys.has(getWordKey(word))),
  );
  const words = [shared, first].find((candidate) =>
    candidate.some(isDistinctive),
  );
  return words?.join(" ") ?? firstName.trim();
};

const getMedian = (values: number[]): number => {
  const sorted = [...values].sort((first, second) => first - second);
  const middle = Math.floor(sorted.length / 2);
  const upper = sorted[middle] ?? 0;
  return sorted.length % 2 === 0
    ? ((sorted[middle - 1] ?? 0) + upper) / 2
    : upper;
};

const DAYS_PER_MONTH = 30.44;

/** Gets the cadence that fits the gaps between dates, or null if they are not regular. */
export const getSuggestedCadence = (
  dates: string[],
): IRecurringCadence | null => {
  const sorted = [...new Set(dates)].sort();
  const gaps = sorted
    .slice(1)
    .map((date, index) =>
      Math.round(dayjs(date).diff(dayjs(sorted[index]), "day", true)),
    );
  if (gaps.length === 0) {
    return null;
  }

  // Ignore the odd skipped or extra payment, but not a pattern without a usual gap.
  const median = getMedian(gaps);
  const tolerance = Math.max(1, Math.min(10, median * 0.15));
  const usualGaps = gaps.filter((gap) => Math.abs(gap - median) <= tolerance);
  if (usualGaps.length * 3 < gaps.length * 2) {
    return null;
  }

  const gap =
    usualGaps.reduce((total, value) => total + value, 0) / usualGaps.length;
  if (gap >= 6 && gap <= 8) {
    return recurringScheduleCadences.Weekly;
  }
  if (gap >= 13 && gap < 14.6) {
    return recurringScheduleCadences.EveryTwoWeeks;
  }
  if (gap >= 14.6 && gap <= 17) {
    return recurringScheduleCadences.TwiceAMonth;
  }

  const months = Math.round(gap / DAYS_PER_MONTH);
  if (
    months < 1 ||
    months > 12 ||
    Math.abs(gap - months * DAYS_PER_MONTH) > Math.min(12, 3 + months * 2)
  ) {
    return null;
  }
  return months === 12
    ? recurringScheduleCadences.Yearly
    : createRecurringCadence(RecurringCadenceUnits.Month, months);
};

/** Gets the amount type and amount. Mostly equal payments keep the latest amount. */
export const getSuggestedAmount = (
  transactions: Pick<ITransaction, "amount" | "date">[],
): { amountMode: RecurringAmountMode; amount: number } => {
  const amounts = [...transactions]
    .sort((first, second) => first.date.localeCompare(second.date))
    .map((transaction) => transaction.amount);
  const hasUsualAmount = amounts.some(
    (amount) =>
      amounts.filter((other) => other === amount).length * 2 > amounts.length,
  );
  return hasUsualAmount
    ? {
        amountMode: RecurringAmountModes.Fixed,
        amount: amounts.at(-1) ?? 0,
      }
    : {
        amountMode: RecurringAmountModes.Automatic,
        amount: Math.round(getMedian(amounts) * 100) / 100,
      };
};

export interface RecurringRuleSuggestion {
  accountID: string;
  merchantName: string;
  category: string;
  cadence: IRecurringCadence;
  startDate: string;
  amountMode: RecurringAmountMode;
  amount: number;
}

/** Suggests a rule from the transactions the user selected. */
export const getRecurringRuleSuggestion = (
  transactions: ITransaction[],
): RecurringRuleSuggestion | null => {
  const sorted = [...transactions].sort((first, second) =>
    first.date.localeCompare(second.date),
  );
  const earliest = sorted[0];
  if (!earliest) {
    return null;
  }

  const latestFirst = [...sorted].reverse();
  const categorized = latestFirst.find((transaction) => transaction.category);
  return {
    accountID: earliest.accountID,
    merchantName: getCleanMerchantName(
      latestFirst.map((transaction) => transaction.merchantName ?? ""),
    ),
    category: categorized?.subcategory || categorized?.category || "",
    cadence:
      getSuggestedCadence(sorted.map((transaction) => transaction.date)) ??
      defaultRecurringCadence,
    startDate: dayjs(earliest.date).format(DATE_FORMAT),
    ...getSuggestedAmount(sorted),
  };
};
