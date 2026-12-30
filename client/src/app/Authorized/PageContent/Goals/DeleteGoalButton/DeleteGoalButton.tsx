import { Stack } from "@mantine/core";
import {
  ActionIcon,
  ActionIconProps,
  BodyText,
  Button,
  Popover,
} from "@teelur/budget-board-ui";
import { TrashIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { useDeleteGoalMutation } from "~/hooks/mutations/goals/useDeleteGoalMutation";
import { IGoalResponse } from "~/models/goal";

interface DeleteGoalButtonProps {
  goal: IGoalResponse;
  variant?: ActionIconProps["variant"];
  h?: ActionIconProps["h"];
}

const DeleteGoalButton = (props: DeleteGoalButtonProps): React.ReactNode => {
  const { t } = useTranslation();
  const deleteGoalMutation = useDeleteGoalMutation();

  return (
    <Popover trapFocus>
      <Popover.Target>
        <ActionIcon
          variant={props.variant ?? "filled"}
          color="error"
          size="compact-sm"
          h={props.h}
          aria-label={t("delete_goal", { goal: props.goal.name })}
        >
          <TrashIcon size="1rem" />
        </ActionIcon>
      </Popover.Target>
      <Popover.Dropdown maw={280}>
        <Stack gap={5}>
          <BodyText tone="primary" size="sm">
            {t("confirm_delete_goal_message", { goal: props.goal.name })}
          </BodyText>
          <BodyText tone="secondary" size="xs">
            {props.goal.category
              ? t("delete_goal_with_category_message", {
                  category: props.goal.category,
                })
              : t("delete_goal_message")}
          </BodyText>
          <Button
            variant="filled"
            color="error"
            size="compact-xs"
            loading={deleteGoalMutation.isPending}
            onClick={() => deleteGoalMutation.mutate(props.goal.id)}
          >
            {t("delete")}
          </Button>
        </Stack>
      </Popover.Dropdown>
    </Popover>
  );
};

export default DeleteGoalButton;
