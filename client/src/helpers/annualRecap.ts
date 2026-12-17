import type { IAccountResponse } from "~/models/account";
import type { IAccountTypeResponse } from "~/models/accountType";
import type { IAssetResponse } from "~/models/asset";
import type { IBalanceResponse } from "~/models/balance";
import type { ICategoryResponse } from "~/models/category";
import type { ITransaction } from "~/models/transaction";
import type { IValueResponse } from "~/models/value";

export interface AnnualRecapCategory {
  value: string;
  amount: number;
  transactionCount: number;
}

export interface AnnualRecapMerchant {
  name: string;
  amount: number;
  transactionCount: number;
}

export interface AnnualRecapMonthlyActivity {
  month: number;
  income: number;
  spending: number;
  netCashFlow: number;
  transactionCount: number;
}

export interface AnnualRecapCashFlowSwing {
  fromMonth: number;
  toMonth: number;
  change: number;
}

export interface AnnualRecapLargestExpense {
  merchantName: string | null;
  date: string;
  amount: number;
}

export interface AnnualRecapAccountValues {
  assetsAtStart: number | null;
  assetsAtEnd: number | null;
  assetsChange: number | null;
  liabilitiesAtStart: number | null;
  liabilitiesAtEnd: number | null;
  liabilitiesChange: number | null;
  netWorthAtStart: number | null;
  netWorthAtEnd: number | null;
  netWorthChange: number | null;
  hasCompleteHistory: boolean;
}

export interface AnnualRecapTrackedAssets {
  valueAtStart: number | null;
  valueAtEnd: number | null;
  valueChange: number | null;
  assetCount: number;
  trackedAssetCount: number;
  topAsset: { name: string; value: number } | null;
  hasCompleteHistory: boolean;
}

export interface AnnualRecapStats {
  year: number;
  asOfDate: string;
  transactionCount: number;
  income: number;
  spending: number;
  netCashFlow: number;
  topSpendingCategory: AnnualRecapCategory | null;
  topMerchant: AnnualRecapMerchant | null;
  mostFrequentMerchant: AnnualRecapMerchant | null;
  highestSpendingMonth: { month: number; amount: number } | null;
  quietestSpendingMonth: { month: number; amount: number } | null;
  monthlyActivity: AnnualRecapMonthlyActivity[];
  highestNetCashFlowMonth: { month: number; amount: number } | null;
  positiveCashFlowMonths: number;
  longestPositiveCashFlowStreak: number;
  biggestCashFlowSwing: AnnualRecapCashFlowSwing | null;
  largestExpense: AnnualRecapLargestExpense | null;
  accountValues: AnnualRecapAccountValues;
  trackedAssets: AnnualRecapTrackedAssets;
}

interface BuildAnnualRecapStatsParams {
  year: number;
  asOfDate: string;
  transactions: ITransaction[];
  categories: ICategoryResponse[];
  accounts: IAccountResponse[];
  accountTypes: IAccountTypeResponse[];
  balances: IBalanceResponse[];
  assets: IAssetResponse[];
  values: IValueResponse[];
}

interface BalanceTotals {
  assets: number;
  liabilities: number;
  netWorth: number;
}

const normalize = (value: string | null | undefined): string =>
  (value ?? "").trim().toLocaleLowerCase();

const dateOnly = (value: string | null | undefined): string | null => {
  const date = value?.slice(0, 10);
  return date && /^\d{4}-\d{2}-\d{2}$/.test(date) ? date : null;
};

const getLatestAtOrBefore = <T extends { date: string }>(
  records: T[],
  date: string,
): T | null => {
  let latest: T | null = null;
  let latestDate: string | null = null;

  records.forEach((record) => {
    const recordDate = dateOnly(record.date);
    if (
      recordDate !== null &&
      recordDate <= date &&
      (latestDate === null || recordDate >= latestDate)
    ) {
      latest = record;
      latestDate = recordDate;
    }
  });

  return latest;
};

const getTopByAmount = <T extends { amount: number; value: string }>(
  totals: Map<string, T>,
): T | null =>
  [...totals.values()].sort(
    (left, right) =>
      right.amount - left.amount || left.value.localeCompare(right.value),
  )[0] ?? null;

const getVisibleAccounts = (accounts: IAccountResponse[]) =>
  accounts.filter(
    (account) => !account.hideAccount && account.deleted === null,
  );

const getVisibleAssets = (assets: IAssetResponse[]) =>
  assets.filter((asset) => !asset.hide && !asset.deleted);

export const isAnnualRecapAvailable = (date: Date): boolean =>
  date.getMonth() === 11;

export const getAnnualRecapCashFlowIntensity = (
  netCashFlow: number,
  largestAbsoluteMonthlyCashFlow: number,
): number => {
  if (
    !Number.isFinite(netCashFlow) ||
    !Number.isFinite(largestAbsoluteMonthlyCashFlow) ||
    largestAbsoluteMonthlyCashFlow <= 0
  ) {
    return 0;
  }

  return Math.min(Math.abs(netCashFlow) / largestAbsoluteMonthlyCashFlow, 1);
};

export const buildAnnualRecapStats = ({
  year,
  asOfDate,
  transactions,
  categories,
  accounts,
  accountTypes,
  balances,
  assets,
  values,
}: BuildAnnualRecapStatsParams): AnnualRecapStats => {
  const yearStart = `${year}-01-01`;
  const normalizedAsOfDate = dateOnly(asOfDate);
  const cutoff =
    normalizedAsOfDate !== null && normalizedAsOfDate.slice(0, 4) === `${year}`
      ? normalizedAsOfDate
      : `${year}-12-31`;

  const transferCategoryValues = new Set(
    categories
      .filter(
        (category) =>
          normalize(category.value) === "transfer" ||
          normalize(category.parent) === "transfer",
      )
      .map((category) => normalize(category.value)),
  );
  transferCategoryValues.add("transfer");

  const monthCount = Number(cutoff.slice(5, 7));
  const monthlyActivity = Array.from(
    { length: monthCount },
    (_, index): AnnualRecapMonthlyActivity => ({
      month: index + 1,
      income: 0,
      spending: 0,
      netCashFlow: 0,
      transactionCount: 0,
    }),
  );
  const monthlyActivityByMonth = new Map(
    monthlyActivity.map((activity) => [activity.month, activity]),
  );
  const budgetTransactionAccountIds = new Set(
    accounts
      .filter((account) => !account.hideTransactions)
      .map((account) => account.id),
  );
  const budgetTransactions = transactions.filter((transaction) => {
    const date = dateOnly(transaction.date);
    return (
      date !== null &&
      date >= yearStart &&
      date <= cutoff &&
      transaction.deleted === null &&
      budgetTransactionAccountIds.has(transaction.accountID)
    );
  });
  const cashFlowTransactionCountsByMonth = new Map<number, number>();
  budgetTransactions.forEach((transaction) => {
    if (!Number.isFinite(transaction.amount)) {
      return;
    }

    const month = Number(dateOnly(transaction.date)?.slice(5, 7));
    const monthActivity = monthlyActivityByMonth.get(month)!;
    monthActivity.netCashFlow += transaction.amount;
    cashFlowTransactionCountsByMonth.set(
      month,
      (cashFlowTransactionCountsByMonth.get(month) ?? 0) + 1,
    );
  });
  const eligibleTransactions = budgetTransactions.filter((transaction) => {
    const category = normalize(transaction.category);
    const subcategory = normalize(transaction.subcategory);

    return (
      transaction.linkedTransactionID === null &&
      !transferCategoryValues.has(category) &&
      !transferCategoryValues.has(subcategory)
    );
  });

  const categoryTypes = new Map(
    categories.map((category) => [
      normalize(category.value),
      normalize(category.categoryType),
    ]),
  );
  const categoriesByValue = new Map<
    string,
    { value: string; amount: number; transactionCount: number }
  >();
  const merchantsByName = new Map<
    string,
    { value: string; name: string; amount: number; transactionCount: number }
  >();

  let income = 0;
  let spending = 0;
  let largestExpense: AnnualRecapLargestExpense | null = null;
  let transactionCount = 0;

  eligibleTransactions.forEach((transaction) => {
    const amount = Math.abs(transaction.amount);
    if (!Number.isFinite(amount) || amount === 0) {
      return;
    }

    const categoryType = categoryTypes.get(normalize(transaction.category));
    const isIncome =
      categoryType === "income" ||
      (categoryType !== "expense" && transaction.amount > 0);
    const isExpense =
      categoryType === "expense" ||
      (categoryType !== "income" && transaction.amount < 0);
    if (!isIncome && !isExpense) {
      return;
    }

    transactionCount += 1;
    const month = Number(dateOnly(transaction.date)?.slice(5, 7));
    const monthActivity = monthlyActivityByMonth.get(month)!;
    monthActivity.transactionCount += 1;
    if (isIncome) {
      income += amount;
      monthActivity.income += amount;
      return;
    }

    spending += amount;
    monthActivity.spending += amount;

    const categoryValue =
      transaction.subcategory?.trim() || transaction.category?.trim() || "";
    const categoryKey = normalize(categoryValue);
    if (categoryKey.length > 0) {
      const currentCategory = categoriesByValue.get(categoryKey);
      categoriesByValue.set(categoryKey, {
        value: currentCategory?.value ?? categoryValue,
        amount: (currentCategory?.amount ?? 0) + amount,
        transactionCount: (currentCategory?.transactionCount ?? 0) + 1,
      });
    }

    const merchantName = transaction.merchantName?.trim();
    if (merchantName) {
      const merchantKey = normalize(merchantName);
      const currentMerchant = merchantsByName.get(merchantKey);
      merchantsByName.set(merchantKey, {
        value: merchantKey,
        name: currentMerchant?.name ?? merchantName,
        amount: (currentMerchant?.amount ?? 0) + amount,
        transactionCount: (currentMerchant?.transactionCount ?? 0) + 1,
      });
    }

    if (largestExpense === null || amount > largestExpense.amount) {
      largestExpense = {
        merchantName: merchantName ?? null,
        date: dateOnly(transaction.date)!,
        amount,
      };
    }
  });

  const categoryTotals = new Map(
    [...categoriesByValue].map(([key, category]) => [
      key,
      { ...category, value: category.value },
    ]),
  );
  const merchantTotals = new Map(
    [...merchantsByName].map(([key, merchant]) => [key, merchant]),
  );
  const spendingMonths = monthlyActivity
    .filter((activity) => activity.spending > 0)
    .sort(
      (left, right) =>
        right.spending - left.spending || left.month - right.month,
    );
  const highestSpendingMonth = spendingMonths[0]
    ? {
        month: spendingMonths[0].month,
        amount: spendingMonths[0].spending,
      }
    : null;
  const quietestSpendingMonth = spendingMonths.at(-1)
    ? {
        month: spendingMonths.at(-1)!.month,
        amount: spendingMonths.at(-1)!.spending,
      }
    : null;
  const mostFrequentMerchant = [...merchantTotals.values()].sort(
    (left, right) =>
      right.transactionCount - left.transactionCount ||
      right.amount - left.amount ||
      left.name.localeCompare(right.name),
  )[0];
  const highestNetCashFlowMonth =
    monthlyActivity
      .filter((activity) => activity.netCashFlow > 0)
      .sort(
        (left, right) =>
          right.netCashFlow - left.netCashFlow || left.month - right.month,
      )
      .map((activity) => ({
        month: activity.month,
        amount: activity.netCashFlow,
      }))[0] ?? null;
  const positiveCashFlowMonths = monthlyActivity.filter(
    (activity) => activity.netCashFlow > 0,
  ).length;
  let longestPositiveCashFlowStreak = 0;
  let currentPositiveCashFlowStreak = 0;
  monthlyActivity.forEach((activity) => {
    currentPositiveCashFlowStreak =
      activity.netCashFlow > 0 ? currentPositiveCashFlowStreak + 1 : 0;
    longestPositiveCashFlowStreak = Math.max(
      longestPositiveCashFlowStreak,
      currentPositiveCashFlowStreak,
    );
  });
  let biggestCashFlowSwing: AnnualRecapCashFlowSwing | null = null;
  for (let index = 1; index < monthlyActivity.length; index += 1) {
    const previous = monthlyActivity[index - 1]!;
    const current = monthlyActivity[index]!;
    if (
      (cashFlowTransactionCountsByMonth.get(previous.month) ?? 0) === 0 ||
      (cashFlowTransactionCountsByMonth.get(current.month) ?? 0) === 0
    ) {
      continue;
    }

    const change = current.netCashFlow - previous.netCashFlow;
    if (change === 0) {
      continue;
    }

    if (
      biggestCashFlowSwing === null ||
      Math.abs(change) > Math.abs(biggestCashFlowSwing.change)
    ) {
      biggestCashFlowSwing = {
        fromMonth: previous.month,
        toMonth: current.month,
        change,
      };
    }
  }

  const visibleAccounts = getVisibleAccounts(accounts);
  const balancesByAccount = new Map<string, IBalanceResponse[]>();
  balances.forEach((balance) => {
    const accountBalances = balancesByAccount.get(balance.accountID) ?? [];
    accountBalances.push(balance);
    balancesByAccount.set(balance.accountID, accountBalances);
  });
  const liabilityAccountTypes = new Set(
    accountTypes
      .filter(
        (accountType) => normalize(accountType.classification) === "liability",
      )
      .map((accountType) => normalize(accountType.value)),
  );
  const getAccountTotals = (
    date: string,
  ): {
    totals: BalanceTotals | null;
    complete: boolean;
  } => {
    if (visibleAccounts.length === 0) {
      return { totals: null, complete: false };
    }

    let assetsTotal = 0;
    let liabilitiesTotal = 0;
    let accountCount = 0;
    let complete = true;

    visibleAccounts.forEach((account) => {
      const balance = getLatestAtOrBefore(
        balancesByAccount.get(account.id) ?? [],
        date,
      );
      if (balance === null) {
        complete = false;
        return;
      }

      accountCount += 1;
      if (liabilityAccountTypes.has(normalize(account.type))) {
        liabilitiesTotal += balance.amount;
      } else {
        assetsTotal += balance.amount;
      }
    });

    return {
      totals:
        accountCount === 0
          ? null
          : {
              assets: assetsTotal,
              liabilities: liabilitiesTotal,
              netWorth: assetsTotal + liabilitiesTotal,
            },
      complete,
    };
  };

  const openingAccountTotals = getAccountTotals(yearStart);
  const endingAccountTotals = getAccountTotals(cutoff);
  const hasCompleteAccountHistory =
    openingAccountTotals.complete && endingAccountTotals.complete;

  const valuesByAsset = new Map<string, IValueResponse[]>();
  values.forEach((value) => {
    const assetValues = valuesByAsset.get(value.assetID) ?? [];
    assetValues.push(value);
    valuesByAsset.set(value.assetID, assetValues);
  });
  const visibleAssets = getVisibleAssets(assets);
  const getAssetValueAt = (
    asset: IAssetResponse,
    date: string,
    allowCurrentValue: boolean,
  ): number | null => {
    const historicalValue = getLatestAtOrBefore(
      valuesByAsset.get(asset.id) ?? [],
      date,
    );
    if (historicalValue !== null) {
      return historicalValue.amount;
    }

    const valueDate = dateOnly(asset.valueDate);
    return allowCurrentValue && valueDate !== null && valueDate <= date
      ? asset.currentValue
      : null;
  };

  const assetStartingValues = visibleAssets
    .map((asset) => getAssetValueAt(asset, yearStart, false))
    .filter((value): value is number => value !== null);
  const assetEndingValues = visibleAssets
    .map((asset) => getAssetValueAt(asset, cutoff, true))
    .filter((value): value is number => value !== null);
  const hasCompleteAssetHistory =
    visibleAssets.length > 0 &&
    assetStartingValues.length === visibleAssets.length &&
    assetEndingValues.length === visibleAssets.length;
  const topAsset =
    visibleAssets
      .map((asset) => ({
        name: asset.name,
        value: getAssetValueAt(asset, cutoff, true),
      }))
      .filter(
        (asset): asset is { name: string; value: number } =>
          asset.value !== null,
      )
      .sort(
        (left, right) =>
          right.value - left.value || left.name.localeCompare(right.name),
      )[0] ?? null;

  const assetsAtStart = openingAccountTotals.totals?.assets ?? null;
  const assetsAtEnd = endingAccountTotals.totals?.assets ?? null;
  const liabilitiesAtStart = openingAccountTotals.totals?.liabilities ?? null;
  const liabilitiesAtEnd = endingAccountTotals.totals?.liabilities ?? null;
  const netWorthAtStart = openingAccountTotals.totals?.netWorth ?? null;
  const netWorthAtEnd = endingAccountTotals.totals?.netWorth ?? null;
  const valueAtStart =
    assetStartingValues.length > 0
      ? assetStartingValues.reduce((total, value) => total + value, 0)
      : null;
  const valueAtEnd =
    assetEndingValues.length > 0
      ? assetEndingValues.reduce((total, value) => total + value, 0)
      : null;

  return {
    year,
    asOfDate: cutoff,
    transactionCount,
    income,
    spending,
    netCashFlow: monthlyActivity.reduce(
      (total, activity) => total + activity.netCashFlow,
      0,
    ),
    topSpendingCategory: getTopByAmount(categoryTotals),
    topMerchant: (() => {
      const merchant = [...merchantTotals.values()].sort(
        (left, right) =>
          right.amount - left.amount || left.name.localeCompare(right.name),
      )[0];
      return merchant
        ? {
            name: merchant.name,
            amount: merchant.amount,
            transactionCount: merchant.transactionCount,
          }
        : null;
    })(),
    mostFrequentMerchant: mostFrequentMerchant
      ? {
          name: mostFrequentMerchant.name,
          amount: mostFrequentMerchant.amount,
          transactionCount: mostFrequentMerchant.transactionCount,
        }
      : null,
    highestSpendingMonth,
    quietestSpendingMonth,
    monthlyActivity,
    highestNetCashFlowMonth,
    positiveCashFlowMonths,
    longestPositiveCashFlowStreak,
    biggestCashFlowSwing,
    largestExpense,
    accountValues: {
      assetsAtStart,
      assetsAtEnd,
      assetsChange:
        hasCompleteAccountHistory &&
        assetsAtStart !== null &&
        assetsAtEnd !== null
          ? assetsAtEnd - assetsAtStart
          : null,
      liabilitiesAtStart,
      liabilitiesAtEnd,
      liabilitiesChange:
        hasCompleteAccountHistory &&
        liabilitiesAtStart !== null &&
        liabilitiesAtEnd !== null
          ? liabilitiesAtEnd - liabilitiesAtStart
          : null,
      netWorthAtStart,
      netWorthAtEnd,
      netWorthChange:
        hasCompleteAccountHistory &&
        netWorthAtStart !== null &&
        netWorthAtEnd !== null
          ? netWorthAtEnd - netWorthAtStart
          : null,
      hasCompleteHistory: hasCompleteAccountHistory,
    },
    trackedAssets: {
      valueAtStart,
      valueAtEnd,
      valueChange:
        hasCompleteAssetHistory && valueAtStart !== null && valueAtEnd !== null
          ? valueAtEnd - valueAtStart
          : null,
      assetCount: assetEndingValues.length,
      trackedAssetCount: visibleAssets.length,
      topAsset,
      hasCompleteHistory: hasCompleteAssetHistory,
    },
  };
};
