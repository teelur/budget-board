import { Group, Stack } from "@mantine/core";
import { BodyText, Card } from "@teelur/budget-board-ui";
import React from "react";
import { getRecurringMonthTotal } from "~/helpers/recurringRules";
import { IRecurringMonthPayment } from "~/models/recurringRule";
import RecurringAmount from "../RecurringAmount/RecurringAmount";

interface RecurringMonthTotalProps {
  label: string;
  paidLabel: string;
  payments: IRecurringMonthPayment[];
}

const RecurringMonthTotal = (
  props: RecurringMonthTotalProps,
): React.ReactNode => {
  const total = getRecurringMonthTotal(props.payments);

  return (
    <Card>
      <Stack gap="0.125rem">
        <BodyText tone="secondary" size="sm">
          {props.label}
        </BodyText>
        <RecurringAmount amount={total.expected} size="lg" />
        <Group gap="0.25rem">
          <BodyText tone="secondary" size="sm">
            {props.paidLabel}
          </BodyText>
          <RecurringAmount amount={total.paid} />
        </Group>
      </Stack>
    </Card>
  );
};

export default RecurringMonthTotal;
