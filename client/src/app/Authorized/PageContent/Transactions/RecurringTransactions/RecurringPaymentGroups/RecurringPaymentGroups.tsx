import { Stack } from "@mantine/core";
import { HeadingText } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { recurringStatusLabels } from "~/helpers/recurringRules";
import {
  IRecurringMonthPayment,
  RecurringPaymentStatuses,
} from "~/models/recurringRule";
import RecurringMonthPayment from "../RecurringMonthPayment/RecurringMonthPayment";

interface RecurringPaymentGroupsProps {
  payments: IRecurringMonthPayment[];
  /** Heading level of each group. */
  level: 5 | 6;
  onEdit: (ruleID: string) => void;
  onOpenDetails: (ruleID: string) => void;
}

// What needs attention comes first.
const statusOrder = [
  RecurringPaymentStatuses.Late,
  RecurringPaymentStatuses.Due,
  RecurringPaymentStatuses.Missed,
  RecurringPaymentStatuses.Upcoming,
  RecurringPaymentStatuses.Paid,
  RecurringPaymentStatuses.Skipped,
];

const RecurringPaymentGroups = (
  props: RecurringPaymentGroupsProps,
): React.ReactNode => {
  const { t } = useTranslation();

  return statusOrder.map((status) => {
    const group = props.payments.filter((payment) => payment.status === status);
    return group.length === 0 ? null : (
      <Stack key={status} gap="0.25rem">
        <HeadingText tone="secondary" level={props.level}>
          {t("recurring_group", {
            status: t(recurringStatusLabels[status]),
            count: group.length,
          })}
        </HeadingText>
        {group.map((payment) => (
          <RecurringMonthPayment
            key={`${payment.ruleID} ${payment.dueDate}`}
            payment={payment}
            onEdit={() => props.onEdit(payment.ruleID)}
            onOpenDetails={() => props.onOpenDetails(payment.ruleID)}
          />
        ))}
      </Stack>
    );
  });
};

export default RecurringPaymentGroups;
