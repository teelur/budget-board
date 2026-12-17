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
  award?: string;
  monthlyActivity?: AnnualRecapStats["monthlyActivity"];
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
  previousYearStats?: AnnualRecapStats;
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
  previousYearStats,
}: BuildAnnualRecapPresentationParams): AnnualRecapPresentation => {
  const topCategory = stats.topSpendingCategory;
  const topMerchant = stats.topMerchant;
  const frequentMerchant = stats.mostFrequentMerchant;
  const largestExpense = stats.largestExpense;
  const accountValues = stats.accountValues;
  const trackedAssets = stats.trackedAssets;
  const spendingMonth = stats.highestSpendingMonth
    ? formatMonth(stats.highestSpendingMonth.month)
    : t("annual_recap_no_spending");
  const comparablePreviousYearStats =
    previousYearStats !== undefined &&
    previousYearStats.year === stats.year - 1 &&
    previousYearStats.asOfDate.slice(5) === stats.asOfDate.slice(5) &&
    previousYearStats.transactionCount > 0 &&
    stats.transactionCount > 0
      ? previousYearStats
      : undefined;
  const hasAccountValues =
    accountValues.assetsAtEnd !== null ||
    accountValues.liabilitiesAtEnd !== null ||
    accountValues.netWorthAtEnd !== null;

  const slides: AnnualRecapStorySlide[] = [
    {
      title: t("annual_recap_overview_title", { year: stats.year }),
      description: t("annual_recap_overview_description"),
      metrics: [
        {
          label: t("annual_recap_spending"),
          value: formatAmount(stats.spending),
        },
        { label: t("income"), value: formatAmount(stats.income) },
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
  ];

  if (stats.spending > 0) {
    slides.push({
      title: t("annual_recap_spending_title"),
      description: t("annual_recap_spending_description"),
      award: topCategory ? t("annual_recap_award_category_mvp") : undefined,
      metrics: [
        ...(topCategory
          ? [
              {
                label: t("annual_recap_top_category"),
                value: formatText(formatCategory(topCategory.value)),
                detail: t("annual_recap_category_total", {
                  amount: formatAmount(topCategory.amount),
                  count: formatCount(topCategory.transactionCount),
                }),
              },
            ]
          : []),
        ...(topMerchant
          ? [
              {
                label: t("annual_recap_top_merchant"),
                value: formatText(topMerchant.name),
                detail: t("annual_recap_merchant_total", {
                  amount: formatAmount(topMerchant.amount),
                  count: formatCount(topMerchant.transactionCount),
                }),
              },
            ]
          : []),
        ...(stats.highestSpendingMonth
          ? [
              {
                label: t("annual_recap_biggest_spending_month"),
                value: spendingMonth,
                detail: formatAmount(stats.highestSpendingMonth.amount),
              },
            ]
          : []),
        ...(largestExpense
          ? [
              {
                label: t("annual_recap_largest_expense"),
                value: formatAmount(largestExpense.amount),
                detail: `${formatText(largestExpense.merchantName ?? t("annual_recap_unknown_merchant"))} · ${formatDate(largestExpense.date)}`,
              },
            ]
          : []),
      ],
    });
  }

  if (frequentMerchant) {
    slides.push({
      title: t("annual_recap_repeat_guest_title"),
      description: t("annual_recap_repeat_guest_description"),
      award: t("annual_recap_award_repeat_guest"),
      metrics: [
        {
          label: t("annual_recap_most_frequent_merchant"),
          value: formatText(frequentMerchant.name),
          detail: t("annual_recap_merchant_total", {
            amount: formatAmount(frequentMerchant.amount),
            count: formatCount(frequentMerchant.transactionCount),
          }),
        },
      ],
    });
  }

  if (stats.transactionCount > 0) {
    const moodboardMetrics: AnnualRecapStoryMetric[] = [];
    if (stats.highestSpendingMonth) {
      moodboardMetrics.push({
        label: t("annual_recap_biggest_spending_month"),
        value: spendingMonth,
        detail: formatAmount(stats.highestSpendingMonth.amount),
      });
    }
    if (
      stats.quietestSpendingMonth &&
      stats.quietestSpendingMonth.month !== stats.highestSpendingMonth?.month
    ) {
      moodboardMetrics.push({
        label: t("annual_recap_quietest_spending_month"),
        value: formatMonth(stats.quietestSpendingMonth.month),
        detail: formatAmount(stats.quietestSpendingMonth.amount),
      });
    }
    if (moodboardMetrics.length === 0) {
      moodboardMetrics.push({
        label: t("annual_recap_spending"),
        value: t("annual_recap_no_spending"),
      });
    }

    slides.push({
      title: t("annual_recap_monthly_moodboard_title"),
      description: t("annual_recap_monthly_moodboard_description", {
        date: formatDate(stats.asOfDate),
      }),
      award: stats.highestNetCashFlowMonth
        ? t("annual_recap_award_main_character_month", {
            month: formatMonth(stats.highestNetCashFlowMonth.month),
          })
        : undefined,
      monthlyActivity: stats.monthlyActivity,
      metrics: moodboardMetrics,
    });
  }

  if (stats.biggestCashFlowSwing) {
    const fromMonth =
      stats.monthlyActivity[stats.biggestCashFlowSwing.fromMonth - 1]!;
    const toMonth =
      stats.monthlyActivity[stats.biggestCashFlowSwing.toMonth - 1]!;
    slides.push({
      title: t("annual_recap_plot_twist_title"),
      description: t("annual_recap_plot_twist_description"),
      award: t("annual_recap_award_plot_twist"),
      metrics: [
        {
          label: t("annual_recap_cash_flow_swing"),
          value: formatAmount(stats.biggestCashFlowSwing.change),
          detail: t("annual_recap_month_to_month", {
            from: formatMonth(stats.biggestCashFlowSwing.fromMonth),
            to: formatMonth(stats.biggestCashFlowSwing.toMonth),
          }),
        },
        {
          label: t("annual_recap_cash_flow_in_month", {
            month: formatMonth(fromMonth.month),
          }),
          value: formatAmount(fromMonth.netCashFlow),
        },
        {
          label: t("annual_recap_cash_flow_in_month", {
            month: formatMonth(toMonth.month),
          }),
          value: formatAmount(toMonth.netCashFlow),
        },
      ],
    });
  }

  if (comparablePreviousYearStats) {
    const comparisonMetrics = [
      {
        label: t("annual_recap_spending_change"),
        amount: stats.spending - comparablePreviousYearStats.spending,
        previousAmount: comparablePreviousYearStats.spending,
      },
      {
        label: t("annual_recap_income_change"),
        amount: stats.income - comparablePreviousYearStats.income,
        previousAmount: comparablePreviousYearStats.income,
      },
      {
        label: t("annual_recap_net_cash_flow_change"),
        amount: stats.netCashFlow - comparablePreviousYearStats.netCashFlow,
        previousAmount: comparablePreviousYearStats.netCashFlow,
      },
    ];
    slides.push({
      title: t("annual_recap_then_now_title"),
      description: t("annual_recap_then_now_description"),
      metrics: comparisonMetrics.map((metric) => ({
        label: metric.label,
        value: formatAmount(metric.amount),
        detail: t("annual_recap_previous_year_amount", {
          amount: formatAmount(metric.previousAmount),
        }),
      })),
    });
  }

  if (stats.transactionCount > 0) {
    slides.push({
      title: t("annual_recap_quiet_wins_title"),
      description: t("annual_recap_quiet_wins_description"),
      metrics: [
        {
          label: t("annual_recap_positive_cash_flow_months"),
          value: formatCount(stats.positiveCashFlowMonths),
        },
        {
          label: t("annual_recap_longest_positive_cash_flow_streak"),
          value: formatCount(stats.longestPositiveCashFlowStreak),
          detail: t("annual_recap_months_in_a_row"),
        },
        {
          label: t("annual_recap_best_positive_cash_flow_month"),
          value: stats.highestNetCashFlowMonth
            ? formatMonth(stats.highestNetCashFlowMonth.month)
            : t("annual_recap_no_positive_cash_flow"),
          detail: stats.highestNetCashFlowMonth
            ? formatAmount(stats.highestNetCashFlowMonth.amount)
            : undefined,
        },
      ],
    });
  }

  if (hasAccountValues) {
    slides.push({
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
    });
  }

  if (trackedAssets.trackedAssetCount > 0) {
    slides.push({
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
    });
  }

  const imageRows: AnnualRecapImageRow[] = [
    {
      label: t("annual_recap_spending"),
      value: formatAmount(stats.spending),
    },
    { label: t("income"), value: formatAmount(stats.income) },
    {
      label: t("annual_recap_net_cash_flow"),
      value: formatAmount(stats.netCashFlow),
    },
    {
      label: t("annual_recap_eligible_transactions"),
      value: formatCount(stats.transactionCount),
    },
    ...(topCategory
      ? [
          {
            label: t("annual_recap_top_category"),
            value: `${formatText(formatCategory(topCategory.value))} — ${formatAmount(topCategory.amount)}`,
          },
        ]
      : []),
    ...(frequentMerchant
      ? [
          {
            label: t("annual_recap_most_frequent_merchant"),
            value: `${formatText(frequentMerchant.name)} — ${formatCount(frequentMerchant.transactionCount)}`,
          },
        ]
      : []),
    ...(stats.highestSpendingMonth
      ? [
          {
            label: t("annual_recap_biggest_spending_month"),
            value: `${spendingMonth} — ${formatAmount(stats.highestSpendingMonth.amount)}`,
          },
        ]
      : []),
    ...(stats.positiveCashFlowMonths > 0
      ? [
          {
            label: t("annual_recap_positive_cash_flow_months"),
            value: formatCount(stats.positiveCashFlowMonths),
          },
        ]
      : []),
    ...(stats.biggestCashFlowSwing
      ? [
          {
            label: t("annual_recap_cash_flow_swing"),
            value: formatAmount(stats.biggestCashFlowSwing.change),
          },
        ]
      : []),
    ...(comparablePreviousYearStats
      ? [
          {
            label: t("annual_recap_net_cash_flow_change"),
            value: formatAmount(
              stats.netCashFlow - comparablePreviousYearStats.netCashFlow,
            ),
          },
        ]
      : []),
    ...(accountValues.netWorthChange !== null
      ? [
          {
            label: t("annual_recap_net_worth_change"),
            value: formatAmount(accountValues.netWorthChange),
          },
        ]
      : []),
    ...(trackedAssets.valueAtEnd !== null
      ? [
          {
            label: t("annual_recap_tracked_asset_value"),
            value: formatAmount(trackedAssets.valueAtEnd),
          },
        ]
      : []),
  ].slice(0, 12);

  return { slides, imageRows };
};
