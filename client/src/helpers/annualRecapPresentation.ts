import type { TFunction } from "i18next";
import type { AnnualRecapStats } from "./annualRecap";
import type { AnnualRecapImageRow } from "./annualRecapExport";

export interface AnnualRecapStoryMetric {
  label: string;
  value: string;
  detail?: string;
}

export interface AnnualRecapStorySlide {
  title: string;
  description: string;
  metrics: AnnualRecapStoryMetric[];
}

export interface AnnualRecapPresentation {
  slides: AnnualRecapStorySlide[];
  imageRows: AnnualRecapImageRow[];
}

interface BuildAnnualRecapPresentationParams {
  stats: AnnualRecapStats;
  t: TFunction;
  formatAmount: (amount: number) => string;
  formatOptionalAmount: (amount: number | null) => string;
  formatCount: (count: number) => string;
  formatText: (text: string) => string;
  formatCategory: (category: string) => string;
  formatDate: (date: string) => string;
  formatMonth: (month: number) => string;
}

export const buildAnnualRecapPresentation = ({
  stats,
  t,
  formatAmount,
  formatOptionalAmount,
  formatCount,
  formatText,
  formatCategory,
  formatDate,
  formatMonth,
}: BuildAnnualRecapPresentationParams): AnnualRecapPresentation => {
  const topCategory = stats.topSpendingCategory;
  const topMerchant = stats.topMerchant;
  const largestExpense = stats.largestExpense;
  const accountValues = stats.accountValues;
  const trackedAssets = stats.trackedAssets;
  const spendingMonth = stats.highestSpendingMonth
    ? formatMonth(stats.highestSpendingMonth.month)
    : t("annual_recap_no_spending");

  const slides: AnnualRecapStorySlide[] = [
    {
      title: t("annual_recap_overview_title", { year: stats.year }),
      description: t("annual_recap_overview_description"),
      metrics: [
        {
          label: t("annual_recap_spending"),
          value: formatAmount(stats.spending),
        },
        {
          label: t("income"),
          value: formatAmount(stats.income),
        },
        {
          label: t("annual_recap_net_cash_flow"),
          value: formatAmount(stats.netCashFlow),
        },
        {
          label: t("annual_recap_eligible_transactions"),
          value: formatCount(stats.transactionCount),
        },
      ],
    },
    {
      title: t("annual_recap_spending_title"),
      description: t("annual_recap_spending_description"),
      metrics: [
        {
          label: t("annual_recap_top_category"),
          value: topCategory
            ? formatText(formatCategory(topCategory.value))
            : t("annual_recap_no_spending"),
          detail: topCategory
            ? t("annual_recap_category_total", {
                amount: formatAmount(topCategory.amount),
                count: formatCount(topCategory.transactionCount),
              })
            : undefined,
        },
        {
          label: t("annual_recap_top_merchant"),
          value: topMerchant
            ? formatText(topMerchant.name)
            : t("annual_recap_no_spending"),
          detail: topMerchant
            ? t("annual_recap_merchant_total", {
                amount: formatAmount(topMerchant.amount),
                count: formatCount(topMerchant.transactionCount),
              })
            : undefined,
        },
        {
          label: t("annual_recap_biggest_spending_month"),
          value: spendingMonth,
          detail: stats.highestSpendingMonth
            ? formatAmount(stats.highestSpendingMonth.amount)
            : undefined,
        },
        {
          label: t("annual_recap_largest_expense"),
          value: largestExpense
            ? formatAmount(largestExpense.amount)
            : t("annual_recap_no_spending"),
          detail: largestExpense
            ? `${formatText(largestExpense.merchantName ?? t("annual_recap_unknown_merchant"))} · ${formatDate(largestExpense.date)}`
            : undefined,
        },
      ],
    },
    {
      title: t("annual_recap_account_values_title"),
      description: t("annual_recap_account_values_description"),
      metrics: [
        {
          label: t("assets"),
          value: formatOptionalAmount(accountValues.assetsAtEnd),
          detail:
            accountValues.assetsChange === null
              ? t("annual_recap_partial_history")
              : t("annual_recap_change_from_start", {
                  amount: formatAmount(accountValues.assetsChange),
                }),
        },
        {
          label: t("liabilities"),
          value: formatOptionalAmount(accountValues.liabilitiesAtEnd),
          detail:
            accountValues.liabilitiesChange === null
              ? t("annual_recap_partial_history")
              : t("annual_recap_change_from_start", {
                  amount: formatAmount(accountValues.liabilitiesChange),
                }),
        },
        {
          label: t("net_worth"),
          value: formatOptionalAmount(accountValues.netWorthAtEnd),
          detail:
            accountValues.netWorthChange === null
              ? t("annual_recap_partial_history")
              : t("annual_recap_change_from_start", {
                  amount: formatAmount(accountValues.netWorthChange),
                }),
        },
        {
          label: t("annual_recap_net_worth_change"),
          value: formatOptionalAmount(accountValues.netWorthChange),
        },
      ],
    },
    {
      title: t("annual_recap_tracked_assets_title"),
      description: t("annual_recap_tracked_assets_description"),
      metrics: [
        {
          label: t("annual_recap_tracked_asset_count"),
          value: formatCount(trackedAssets.assetCount),
        },
        {
          label: t("annual_recap_tracked_asset_value"),
          value: formatOptionalAmount(trackedAssets.valueAtEnd),
          detail: trackedAssets.hasCompleteHistory
            ? undefined
            : t("annual_recap_partial_history"),
        },
        {
          label: t("annual_recap_tracked_asset_change"),
          value: formatOptionalAmount(trackedAssets.valueChange),
          detail:
            trackedAssets.valueChange === null
              ? t("annual_recap_partial_history")
              : t("annual_recap_change_from_start", {
                  amount: formatAmount(trackedAssets.valueChange),
                }),
        },
        {
          label: t("annual_recap_highest_value_asset"),
          value: trackedAssets.topAsset
            ? formatText(trackedAssets.topAsset.name)
            : t("annual_recap_history_unavailable"),
          detail: trackedAssets.topAsset
            ? formatAmount(trackedAssets.topAsset.value)
            : undefined,
        },
      ],
    },
  ];

  const imageRows: AnnualRecapImageRow[] = [
    {
      label: t("annual_recap_spending"),
      value: formatAmount(stats.spending),
    },
    { label: t("income"), value: formatAmount(stats.income) },
    {
      label: t("annual_recap_eligible_transactions"),
      value: formatCount(stats.transactionCount),
    },
    {
      label: t("annual_recap_top_category"),
      value: topCategory
        ? `${formatText(formatCategory(topCategory.value))} — ${formatAmount(topCategory.amount)}`
        : t("annual_recap_no_spending"),
    },
    {
      label: t("annual_recap_top_merchant"),
      value: topMerchant
        ? `${formatText(topMerchant.name)} — ${formatAmount(topMerchant.amount)}`
        : t("annual_recap_no_spending"),
    },
    {
      label: t("annual_recap_net_worth_change"),
      value: formatOptionalAmount(accountValues.netWorthChange),
    },
    {
      label: t("assets"),
      value: `${formatOptionalAmount(accountValues.assetsAtEnd)} · ${t("annual_recap_change_from_start", { amount: formatOptionalAmount(accountValues.assetsChange) })}${accountValues.hasCompleteHistory ? "" : ` · ${t("annual_recap_partial_history")}`}`,
    },
    {
      label: t("liabilities"),
      value: `${formatOptionalAmount(accountValues.liabilitiesAtEnd)} · ${t("annual_recap_change_from_start", { amount: formatOptionalAmount(accountValues.liabilitiesChange) })}${accountValues.hasCompleteHistory ? "" : ` · ${t("annual_recap_partial_history")}`}`,
    },
    {
      label: t("annual_recap_tracked_asset_value"),
      value: `${formatOptionalAmount(trackedAssets.valueAtEnd)}${trackedAssets.hasCompleteHistory ? "" : ` · ${t("annual_recap_partial_history")}`}`,
    },
    {
      label: t("annual_recap_tracked_asset_change"),
      value: formatOptionalAmount(trackedAssets.valueChange),
    },
    {
      label: t("annual_recap_largest_expense"),
      value: largestExpense
        ? `${formatAmount(largestExpense.amount)} — ${formatText(largestExpense.merchantName ?? t("annual_recap_unknown_merchant"))}`
        : t("annual_recap_no_spending"),
    },
  ];

  return { slides, imageRows };
};
