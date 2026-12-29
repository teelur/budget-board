import { Group, Stack } from "@mantine/core";
import { BodyText, Card } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import RecurringAmount from "../RecurringAmount/RecurringAmount";

interface RecurringTransactionRowProps {
  merchantName: string | null;
  date: string;
  amount: number;
  description?: string;
  /** The actions, shown at the end of the row. */
  children: React.ReactNode;
}

const RecurringTransactionRow = (
  props: RecurringTransactionRowProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, longDateFormat } = useLocale();

  return (
    <Card surface="elevated">
      <Group justify="space-between" wrap="nowrap">
        <Stack gap="0.25rem" miw={0}>
          <BodyText tone="primary" size="sm" fw={500}>
            {props.merchantName || t("no_merchant")}
          </BodyText>
          <Group gap="0.25rem 0.5rem">
            <BodyText tone="secondary" size="sm">
              {dayjs(props.date).format(longDateFormat)}
            </BodyText>
            <RecurringAmount amount={props.amount} />
          </Group>
          {props.description && (
            <BodyText tone="muted" size="sm">
              {props.description}
            </BodyText>
          )}
        </Stack>
        <Group gap="0.25rem" wrap="nowrap">
          {props.children}
        </Group>
      </Group>
    </Card>
  );
};

export default RecurringTransactionRow;
