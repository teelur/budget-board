import { Group } from "@mantine/core";
import { Card, CardHeader } from "@teelur/budget-board-ui";
import { LucideIcon } from "lucide-react";
import React from "react";

interface GoalMetricCardProps {
  title: string;
  icon: LucideIcon;
  actions?: React.ReactNode;
  children: React.ReactNode;
}

const GoalMetricCard = (props: GoalMetricCardProps): React.ReactNode => (
  <Card w="100%">
    <CardHeader icon={<props.icon />} title={props.title}>
      {props.actions && <Group ml="auto">{props.actions}</Group>}
    </CardHeader>
    <Card.Section p="0.5rem">{props.children}</Card.Section>
  </Card>
);

export default GoalMetricCard;
