import { SimpleGrid, Stack } from "@mantine/core";
import { BodyText, MetricTile } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { SignDisplay } from "~/helpers/currency";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import {
  IGoalPayoffPlanResponse,
  PayoffPlanStatus,
  PayoffStrategy,
} from "~/models/goal";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";

interface PayoffSummaryProps {
  plan: IGoalPayoffPlanResponse;
  savedPlan: IGoalPayoffPlanResponse;
  strategy: PayoffStrategy | null;
}

const PayoffSummary = (props: PayoffSummaryProps): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs } = useLocale();
  const formatAmount = useSensitiveAmountFormatter();

  const format = (amount: number): string =>
    formatAmount(amount, SignDisplay.Auto, undefined, 0);

  const isPaidOff = props.plan.status === PayoffPlanStatus.PaidOff;
  // Differences only mean something between two plans that both finish.
  const isComparable =
    isPaidOff &&
    props.plan !== props.savedPlan &&
    props.savedPlan.status === PayoffPlanStatus.PaidOff;

  const getMonthsDifference = (): string | undefined => {
    if (!isComparable) {
      return undefined;
    }

    const sooner = props.savedPlan.months - props.plan.months;
    if (sooner === 0) {
      return t("payoff_same_month");
    }

    return sooner > 0
      ? t("payoff_months_sooner", { count: sooner })
      : t("payoff_months_later", { count: -sooner });
  };

  const getInterestDifference = (): string | undefined => {
    if (!isComparable) {
      return undefined;
    }

    const more = props.plan.totalInterest - props.savedPlan.totalInterest;
    return more > 0
      ? t("payoff_interest_more", { amount: format(more) })
      : t("payoff_interest_less", { amount: format(-more) });
  };

  const getStrategyComparison = (): string | null => {
    if (!isPaidOff || props.plan.otherStrategyTotalInterest === null) {
      return null;
    }

    const savings =
      props.plan.otherStrategyTotalInterest - props.plan.totalInterest;
    const other =
      props.strategy === PayoffStrategy.Snowball
        ? t("avalanche")
        : t("snowball");

    if (Math.round(savings) === 0) {
      return t("payoff_same_interest", { strategy: other });
    }

    return savings > 0
      ? t("payoff_saves_interest", { amount: format(savings), strategy: other })
      : t("payoff_other_saves_interest", {
          amount: format(-savings),
          strategy: other,
        });
  };

  return (
    <Stack gap="0.25rem" aria-live="polite">
      <SimpleGrid cols={{ base: 1, xs: 2 }} spacing="0.5rem">
        <MetricTile
          variant="plain"
          label={t("debt_free")}
          value={
            isPaidOff
              ? dayjs(props.plan.payoffDate).format("MMM YYYY")
              : t("never")
          }
          detail={getMonthsDifference()}
        />
        <MetricTile
          variant="plain"
          label={t("total_interest")}
          value={isPaidOff ? format(props.plan.totalInterest) : "—"}
          detail={getInterestDifference()}
        />
      </SimpleGrid>
      <BodyText tone="secondary" size="sm">
        {getStrategyComparison()}
      </BodyText>
    </Stack>
  );
};

export default PayoffSummary;
