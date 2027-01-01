import { Grid, Stack } from "@mantine/core";
import { Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { Navigate, useParams } from "react-router";
import SettingsHeading from "~/components/SettingsHeading/SettingsHeading";
import { useGoalsQuery } from "~/hooks/queries/useGoalsQuery";
import CompletedGoalCard from "../CompletedGoalCard/CompletedGoalCard";
import GoalCard from "../GoalCard/GoalCard";
import GoalAccounts from "./GoalAccounts";
import GoalCategoryInfo from "./GoalCategoryInfo";
import GoalHistory from "./GoalHistory";
import GoalForecast from "./GoalForecast/GoalForecast";

const GoalMetrics = (): React.ReactNode => {
  const { t } = useTranslation();
  const { goalId } = useParams();

  const goalsQuery = useGoalsQuery();
  const goal = goalsQuery.data?.find((item) => item.id === goalId);

  if (goalsQuery.isPending) {
    return <Skeleton h={300} w="100%" />;
  }

  // The goal may have just been deleted.
  if (!goal) {
    return <Navigate to="/goals" replace />;
  }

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
      {goal.forecast && <GoalForecast goal={goal} forecast={goal.forecast} />}
      {goal.category && (
        <GoalCategoryInfo
          category={goal.category}
          hasAccounts={goal.accounts.length > 0}
        />
      )}
      {/* Accounts are optional for goals with a category. */}
      {goal.accounts.length > 0 && (
        <Grid gap="0.75rem">
          <Grid.Col span={{ base: 12, md: 8 }}>
            <GoalHistory goal={goal} />
          </Grid.Col>
          <Grid.Col span={{ base: 12, md: 4 }}>
            <GoalAccounts accounts={goal.accounts} />
          </Grid.Col>
        </Grid>
      )}
    </Stack>
  );
};

export default GoalMetrics;
