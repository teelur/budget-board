import { Grid, Group, Stack } from "@mantine/core";
import { useDebouncedValue } from "@mantine/hooks";
import { Badge, BodyText } from "@teelur/budget-board-ui";
import {
  ListOrderedIcon,
  TrendingDownIcon,
  TrendingUpIcon,
} from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { useGoalForecastQuery } from "~/hooks/queries/useGoalForecastQuery";
import { useUpdateGoalMutation } from "~/hooks/mutations/goals/useUpdateGoalMutation";
import {
  ForecastStatus,
  IGoalForecastResponse,
  IGoalResponse,
  PayoffStrategy,
} from "~/models/goal";
import GoalMetricCard from "../GoalMetricCard";
import PayoffStrategyControl from "../../PayoffStrategyControl/PayoffStrategyControl";
import ForecastBalanceChart from "./ForecastBalanceChart";
import ForecastContributionControl from "./ForecastContributionControl";
import ForecastSummary from "./ForecastSummary";
import ForecastWarnings from "./ForecastWarnings";
import PayoffOrder from "./PayoffOrder";

interface GoalForecastProps {
  goal: IGoalResponse;
  forecast: IGoalForecastResponse;
}

const GoalForecast = (props: GoalForecastProps): React.ReactNode => {
  const { t } = useTranslation();
  const updateGoalMutation = useUpdateGoalMutation();

  // The contribution being tried out; null shows the goal's own.
  const [triedContribution, setTriedContribution] = React.useState<
    number | null
  >(null);
  const [debouncedContribution] = useDebouncedValue(triedContribution, 300);

  const isTrying =
    debouncedContribution !== null &&
    debouncedContribution !== props.forecast.monthlyContribution;
  const forecastQuery = useGoalForecastQuery({
    goalId: props.goal.id,
    monthlyContribution: debouncedContribution ?? 0,
    enabled: isTrying,
  });
  const forecast = (isTrying && forecastQuery.data) || props.forecast;

  const saveContribution = () => {
    if (triedContribution === null) {
      return;
    }

    updateGoalMutation.mutate(
      {
        id: props.goal.id,
        monthlyContribution: triedContribution,
        // A goal has either a target date or a contribution.
        ...(props.goal.isCompleteDateEditable && { completeDate: null }),
      },
      { onSuccess: () => setTriedContribution(null) },
    );
  };

  // Savings forecasts have no debts.
  const isDebt = forecast.debts.length > 0;
  const strategy = props.goal.payoffStrategy;
  const canChooseStrategy =
    isDebt && (props.goal.accounts.length > 1 || strategy !== null);

  const getStrategyDescription = (): string => {
    switch (strategy) {
      case PayoffStrategy.Snowball:
        return t("snowball_description");
      case PayoffStrategy.Avalanche:
        return t("avalanche_description");
      default:
        return t("no_strategy_description");
    }
  };

  const getFootnote = (): string => {
    if (!isDebt) {
      return props.goal.category
        ? t("savings_forecast_category_note")
        : t("savings_forecast_note");
    }

    // Only a strategy splits the payment between debts.
    return strategy === null || forecast.isRough || forecast.debts.length === 1
      ? t("payoff_no_new_charges")
      : t("payoff_forecast_note");
  };

  return (
    <Grid gap="0.75rem">
      <Grid.Col span={{ base: 12, md: strategy === null ? 12 : 8 }}>
        <GoalMetricCard
          title={isDebt ? t("payoff_forecast") : t("savings_forecast")}
          icon={isDebt ? TrendingDownIcon : TrendingUpIcon}
        >
          <Stack gap="0.5rem">
            {(canChooseStrategy || forecast.isRough) && (
              <Group gap="0.5rem">
                {canChooseStrategy && (
                  <>
                    <PayoffStrategyControl
                      allowNone={props.goal.accounts.length > 1}
                      value={strategy}
                      disabled={updateGoalMutation.isPending}
                      onChange={(payoffStrategy) =>
                        updateGoalMutation.mutate({
                          id: props.goal.id,
                          payoffStrategy,
                        })
                      }
                    />
                    <BodyText tone="secondary" size="sm">
                      {getStrategyDescription()}
                    </BodyText>
                  </>
                )}
                {forecast.isRough && (
                  <Badge variant="light" color="warning" size="xs">
                    {t("rough_estimate")}
                  </Badge>
                )}
              </Group>
            )}
            <ForecastContributionControl
              isDebt={isDebt}
              contribution={
                triedContribution ?? props.forecast.monthlyContribution
              }
              savedContribution={props.forecast.monthlyContribution}
              usualContribution={props.forecast.usualMonthlyContribution}
              isChanged={
                triedContribution !== null &&
                triedContribution !== props.forecast.monthlyContribution
              }
              isSaving={updateGoalMutation.isPending}
              onChange={setTriedContribution}
              onSave={saveContribution}
              onReset={() => setTriedContribution(null)}
            />
            <ForecastSummary
              isDebt={isDebt}
              // A goal with a category earns no interest.
              showInterest={!props.goal.category}
              forecast={forecast}
              savedForecast={props.forecast}
              strategy={strategy}
            />
            <ForecastWarnings isDebt={isDebt} forecast={forecast} />
            {forecast.status === ForecastStatus.Reached && (
              <ForecastBalanceChart balances={forecast.balances} />
            )}
            <BodyText tone="muted" size="xs">
              {getFootnote()}
            </BodyText>
          </Stack>
        </GoalMetricCard>
      </Grid.Col>
      {strategy !== null && (
        <Grid.Col span={{ base: 12, md: 4 }}>
          <GoalMetricCard title={t("payoff_order")} icon={ListOrderedIcon}>
            <PayoffOrder debts={forecast.debts} />
          </GoalMetricCard>
        </Grid.Col>
      )}
    </Grid>
  );
};

export default GoalForecast;
