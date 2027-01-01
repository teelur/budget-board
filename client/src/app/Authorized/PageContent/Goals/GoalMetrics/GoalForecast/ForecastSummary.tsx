import { SimpleGrid, Stack } from "@mantine/core";
import { BodyText, MetricTile } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { SignDisplay } from "~/helpers/currency";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import {
  ForecastStatus,
  IGoalForecastResponse,
  PayoffStrategy,
} from "~/models/goal";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";

interface ForecastSummaryProps {
  isDebt: boolean;
  showInterest: boolean;
  forecast: IGoalForecastResponse;
  savedForecast: IGoalForecastResponse;
  strategy: PayoffStrategy | null;
}

const ForecastSummary = (props: ForecastSummaryProps): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs } = useLocale();
  const formatAmount = useSensitiveAmountFormatter();

  const format = (amount: number): string =>
    formatAmount(amount, SignDisplay.Auto, undefined, 0);

  const isReached = props.forecast.status === ForecastStatus.Reached;
  // Differences only mean something between two forecasts that both finish.
  const isComparable =
    isReached &&
    props.forecast !== props.savedForecast &&
    props.savedForecast.status === ForecastStatus.Reached;

  const getMonthsDifference = (): string | undefined => {
    if (!isComparable) {
      return undefined;
    }

    const sooner = props.savedForecast.months - props.forecast.months;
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

    const more =
      props.forecast.totalInterest - props.savedForecast.totalInterest;
    return more > 0
      ? t("payoff_interest_more", { amount: format(more) })
      : t("payoff_interest_less", { amount: format(-more) });
  };

  const getStrategyComparison = (): string | null => {
    if (!isReached || props.forecast.otherStrategyTotalInterest === null) {
      return null;
    }

    const savings =
      props.forecast.otherStrategyTotalInterest - props.forecast.totalInterest;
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
          label={props.isDebt ? t("debt_free") : t("goal_reached")}
          value={
            isReached
              ? dayjs(props.forecast.completionDate).format("MMM YYYY")
              : t("never")
          }
          detail={getMonthsDifference()}
        />
        {props.showInterest && (
          <MetricTile
            variant="plain"
            label={props.isDebt ? t("total_interest") : t("interest_earned")}
            value={isReached ? format(props.forecast.totalInterest) : "—"}
            detail={getInterestDifference()}
          />
        )}
      </SimpleGrid>
      <BodyText tone="secondary" size="sm">
        {getStrategyComparison()}
      </BodyText>
    </Stack>
  );
};

export default ForecastSummary;
