import { Group, Stack } from "@mantine/core";
import { BodyText, HeadingText } from "@teelur/budget-board-ui";
import React from "react";

interface SettingSectionHeadingProps {
  title: string;
  description?: React.ReactNode;
  /** A button shown beside the heading, such as one that adds an item. */
  action?: React.ReactNode;
}

const SettingSectionHeading = (
  props: SettingSectionHeadingProps,
): React.ReactNode => {
  return (
    <Group justify="space-between" gap="0.5rem">
      <Stack gap={0} miw={0} flex="1 1 16rem">
        <HeadingText tone="heading" level={5}>
          {props.title}
        </HeadingText>
        {props.description && (
          <BodyText tone="secondary" size="sm">
            {props.description}
          </BodyText>
        )}
      </Stack>
      {props.action}
    </Group>
  );
};

export default SettingSectionHeading;
