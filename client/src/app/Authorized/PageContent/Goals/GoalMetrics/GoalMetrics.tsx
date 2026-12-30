import { Grid, Group, Stack } from "@mantine/core";
import { BodyText, Card, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { Navigate, useParams } from "react-router";
import SettingsHeading from "~/components/SettingsHeading/SettingsHeading";
import { useUpdateGoalMutation } from "~/hooks/mutations/goals/useUpdateGoalMutation";
import { useGoalsQuery } from "~/hooks/queries/useGoalsQuery";
import CompletedGoalCard from "../CompletedGoalCard/CompletedGoalCard";
import GoalCard from "../GoalCard/GoalCard";
import PayoffStrategyControl from "../PayoffStrategyControl/PayoffStrategyControl";
import GoalAccounts from "./GoalAccounts";
import GoalHistory from "./GoalHistory";
import PayoffPlan from "./PayoffPlan/PayoffPlan";

const GoalMetrics = (): React.ReactNode => {
  const { t } = useTranslation();
  const { goalId } = useParams();
  const updateGoalMutation = useUpdateGoalMutation();

  const goalsQuery = useGoalsQuery();
  const goal = goalsQuery.data?.find((item) => item.id === goalId);

  if (goalsQuery.isPending) {
    return <Skeleton h={300} w="100%" />;
  }

  // The goal may have just been deleted.
  if (!goal) {
    return <Navigate to="/goals" replace />;
  }

  const canChooseStrategy =
    goal.completed == null &&
    goal.initialAmount < 0 &&
    goal.accounts.length > 1 &&
    !goal.payoffStrategy;

  return (
    <Stack w="100%" maw={1400} p="0.5rem" gap="0.75rem">
      <SettingsHeading
        title={t("goals")}
        backTo="/goals"
        activeItem={goal.name}
      />
      {goal.completed == null ? (
        <GoalCard goal={goal} />
      ) : (
        <CompletedGoalCard goal={goal} />
      )}
      {canChooseStrategy && (
        <Card w="100%">
          <Group gap="0.5rem">
            <BodyText tone="primary" size="sm">
              {t("payoff_choose_strategy")}
            </BodyText>
            <PayoffStrategyControl
              allowNone
              value={null}
              disabled={updateGoalMutation.isPending}
              onChange={(payoffStrategy) =>
                updateGoalMutation.mutate({ id: goal.id, payoffStrategy })
              }
            />
          </Group>
        </Card>
      )}
      {goal.payoffPlan && <PayoffPlan goal={goal} plan={goal.payoffPlan} />}
      <Grid gap="0.75rem">
        <Grid.Col span={{ base: 12, md: 8 }}>
          <GoalHistory goal={goal} />
        </Grid.Col>
        <Grid.Col span={{ base: 12, md: 4 }}>
          <GoalAccounts accounts={goal.accounts} />
        </Grid.Col>
      </Grid>
    </Stack>
  );
};

export default GoalMetrics;
