import { Stack } from "@mantine/core";
import { BodyText } from "@teelur/budget-board-ui";
import { TagIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import GoalMetricCard from "./GoalMetricCard";

interface GoalCategoryInfoProps {
  category: string;
  hasAccounts: boolean;
}

/** Explains what counts towards a goal with a category. */
const GoalCategoryInfo = (props: GoalCategoryInfoProps): React.ReactNode => {
  const { t } = useTranslation();

  return (
    <GoalMetricCard title={t("goal_progress_explained")} icon={TagIcon}>
      <Stack gap="0.5rem">
        <BodyText tone="primary" size="sm">
          {t("goal_progress_category_message", { category: props.category })}
        </BodyText>
        <BodyText tone="secondary" size="sm">
          {props.hasAccounts
            ? t("goal_progress_transfer_message")
            : t("goal_progress_no_accounts_message")}
        </BodyText>
      </Stack>
    </GoalMetricCard>
  );
};

export default GoalCategoryInfo;
