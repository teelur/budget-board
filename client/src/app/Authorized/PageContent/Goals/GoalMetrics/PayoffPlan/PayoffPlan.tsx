import { Grid, Group, Stack } from "@mantine/core";
import { useDebouncedValue } from "@mantine/hooks";
import { Badge, BodyText } from "@teelur/budget-board-ui";
import { ListOrderedIcon, TrendingDownIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { useGoalPayoffQuery } from "~/hooks/queries/useGoalPayoffQuery";
import { useUpdateGoalMutation } from "~/hooks/mutations/goals/useUpdateGoalMutation";
import {
  IGoalPayoffPlanResponse,
  IGoalResponse,
  PayoffPlanStatus,
  PayoffStrategy,
} from "~/models/goal";
import GoalMetricCard from "../GoalMetricCard";
import PayoffStrategyControl from "../../PayoffStrategyControl/PayoffStrategyControl";
import PayoffBalanceChart from "./PayoffBalanceChart";
import PayoffOrder from "./PayoffOrder";
import PayoffPaymentControl from "./PayoffPaymentControl";
import PayoffSummary from "./PayoffSummary";
import PayoffWarnings from "./PayoffWarnings";

interface PayoffPlanProps {
  goal: IGoalResponse;
  plan: IGoalPayoffPlanResponse;
}

const PayoffPlan = (props: PayoffPlanProps): React.ReactNode => {
  const { t } = useTranslation();
  const updateGoalMutation = useUpdateGoalMutation();

  // The payment being tried out; null shows the goal's own.
  const [triedPayment, setTriedPayment] = React.useState<number | null>(null);
  const [debouncedPayment] = useDebouncedValue(triedPayment, 300);

  const isTrying =
    debouncedPayment !== null && debouncedPayment !== props.plan.monthlyPayment;
  const payoffQuery = useGoalPayoffQuery({
    goalId: props.goal.id,
    monthlyPayment: debouncedPayment ?? 0,
    enabled: isTrying,
  });
  const plan = (isTrying && payoffQuery.data) || props.plan;

  const savePayment = () => {
    if (triedPayment === null) {
      return;
    }

    updateGoalMutation.mutate(
      {
        id: props.goal.id,
        monthlyContribution: triedPayment,
        // A goal has either a target date or a payment.
        ...(props.goal.isCompleteDateEditable && { completeDate: null }),
      },
      { onSuccess: () => setTriedPayment(null) },
    );
  };

  const strategy = props.goal.payoffStrategy;

  return (
    <Grid gap="0.75rem">
      <Grid.Col span={{ base: 12, md: 8 }}>
        <GoalMetricCard title={t("payoff_forecast")} icon={TrendingDownIcon}>
          <Stack gap="0.5rem">
            <Group gap="0.5rem">
              {strategy && (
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
                    {strategy === PayoffStrategy.Snowball
                      ? t("snowball_description")
                      : t("avalanche_description")}
                  </BodyText>
                </>
              )}
              {plan.isRough && (
                <Badge variant="light" color="warning" size="xs">
                  {t("rough_estimate")}
                </Badge>
              )}
            </Group>
            <PayoffPaymentControl
              payment={triedPayment ?? props.plan.monthlyPayment}
              savedPayment={props.plan.monthlyPayment}
              usualPayment={props.plan.usualMonthlyPayment}
              isChanged={
                triedPayment !== null &&
                triedPayment !== props.plan.monthlyPayment
              }
              isSaving={updateGoalMutation.isPending}
              onChange={setTriedPayment}
              onSave={savePayment}
              onReset={() => setTriedPayment(null)}
            />
            <PayoffSummary
              plan={plan}
              savedPlan={props.plan}
              strategy={strategy}
            />
            <PayoffWarnings plan={plan} />
            {plan.status === PayoffPlanStatus.PaidOff && (
              <PayoffBalanceChart balances={plan.balances} />
            )}
            <BodyText tone="muted" size="xs">
              {plan.isRough || plan.debts.length === 1
                ? t("payoff_no_new_charges")
                : t("payoff_forecast_note")}
            </BodyText>
          </Stack>
        </GoalMetricCard>
      </Grid.Col>
      <Grid.Col span={{ base: 12, md: 4 }}>
        <GoalMetricCard title={t("payoff_order")} icon={ListOrderedIcon}>
          <PayoffOrder debts={plan.debts} />
        </GoalMetricCard>
      </Grid.Col>
    </Grid>
  );
};

export default PayoffPlan;
