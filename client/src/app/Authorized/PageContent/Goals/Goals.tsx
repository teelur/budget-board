import { Group, Stack } from "@mantine/core";
import { BodyText, Skeleton } from "@teelur/budget-board-ui";
import { IGoalResponse } from "~/models/goal";
import { AxiosError } from "axios";
import { useNavigate } from "react-router";
import React from "react";
import GoalCard from "./GoalCard/GoalCard";
import GoalsHeader from "./GoalsHeader/GoalsHeader";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { translateAxiosError } from "~/helpers/requests";
import { useTranslation } from "react-i18next";
import { InfoIcon } from "lucide-react";
import { useGoalsQuery } from "~/hooks/queries/useGoalsQuery";
import CompletedGoalCard from "./CompletedGoalCard/CompletedGoalCard";

export enum GoalCategory {
  InProgress = "in_progress",
  Completed = "completed",
}

const Goals = (): React.ReactNode => {
  const [goalCategory, setGoalCategory] = React.useState<string>(
    GoalCategory.InProgress,
  );

  const { t } = useTranslation();
  const navigate = useNavigate();
  const goalsQuery = useGoalsQuery();

  React.useEffect(() => {
    if (goalsQuery.isError) {
      showNotification({
        type: NotificationType.Error,
        message: translateAxiosError(goalsQuery.error as AxiosError),
      });
    }
  }, [goalsQuery.isError]);

  const activeGoals = React.useMemo(
    () => (goalsQuery.data ?? []).filter((goal) => goal.completed == null),
    [goalsQuery.data],
  );

  const completedGoals = React.useMemo(
    () => (goalsQuery.data ?? []).filter((goal) => goal.completed != null),
    [goalsQuery.data],
  );

  const getContent = () => {
    if (goalsQuery.isPending) {
      return <Skeleton h={100} w="100%" />;
    }

    if (goalCategory === GoalCategory.Completed) {
      return completedGoals.length === 0 ? (
        <Group justify="center" align="center" gap="0.5rem">
          <InfoIcon size={20} color="var(--bbui-color-text-muted)" />
          <BodyText tone="muted" size="sm">
            {t("no_goals")}
          </BodyText>
        </Group>
      ) : (
        <Stack gap="0.5rem">
          {completedGoals.map((goal: IGoalResponse) => (
            <CompletedGoalCard key={goal.id} goal={goal} />
          ))}
        </Stack>
      );
    }
    if (goalCategory === GoalCategory.InProgress) {
      return activeGoals.length === 0 ? (
        <Group justify="center" align="center" gap="0.5rem">
          <InfoIcon size={20} color="var(--bbui-color-text-muted)" />
          <BodyText tone="muted" size="sm">
            {t("no_goals")}
          </BodyText>
        </Group>
      ) : (
        <Stack gap="0.5rem">
          {activeGoals.map((goal: IGoalResponse) => (
            <GoalCard
              key={goal.id}
              goal={goal}
              onOpen={() => navigate(`/goals/${goal.id}`)}
            />
          ))}
        </Stack>
      );
    }
    return null;
  };

  return (
    <Stack w="100%" maw={1400} gap="0.75rem">
      <GoalsHeader
        goalCategory={goalCategory}
        setGoalCategory={setGoalCategory}
      />
      {getContent()}
    </Stack>
  );
};

export default Goals;
