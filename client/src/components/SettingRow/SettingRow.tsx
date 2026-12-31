import { Group, Stack } from "@mantine/core";
import { BodyText } from "@teelur/budget-board-ui";
import React from "react";
import classes from "./SettingRow.module.css";

interface SettingRowProps {
  title: string;
  badge?: React.ReactNode;
  description?: React.ReactNode;
  /** Warnings and status, shown below the description. */
  status?: React.ReactNode;
  /**
   * "field" puts the control beside the text when there is room, "stacked"
   * always puts it below, "compact" keeps small controls beside it, and "list"
   * top-aligns a group of checkboxes beside the text.
   */
  layout?: "field" | "stacked" | "compact" | "list";
  children?: React.ReactNode;
}

const SettingRow = ({
  layout = "field",
  ...props
}: SettingRowProps): React.ReactNode => {
  return (
    <div className={classes.container}>
      <div className={classes.row} data-layout={layout}>
        <Stack gap={0} miw={0}>
          <Group gap="0.5rem">
            <BodyText tone="primary" size="md" fw={500}>
              {props.title}
            </BodyText>
            {props.badge}
          </Group>
          {props.description && (
            <BodyText tone="secondary" size="sm">
              {props.description}
            </BodyText>
          )}
          {props.status}
        </Stack>
        {props.children && (
          <div className={classes.control}>{props.children}</div>
        )}
      </div>
    </div>
  );
};

export default SettingRow;
