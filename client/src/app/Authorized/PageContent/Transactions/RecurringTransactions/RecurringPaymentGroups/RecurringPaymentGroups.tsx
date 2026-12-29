import { Stack } from "@mantine/core";
import { HeadingText } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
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
const statusGroups = [
  { status: RecurringPaymentStatuses.Late, label: "recurring_status_late" },
  { status: RecurringPaymentStatuses.Due, label: "recurring_status_due" },
  { status: RecurringPaymentStatuses.Missed, label: "recurring_status_missed" },
  { status: RecurringPaymentStatuses.Upcoming, label: "recurring_upcoming" },
  { status: RecurringPaymentStatuses.Paid, label: "recurring_status_paid" },
  {
    status: RecurringPaymentStatuses.Skipped,
    label: "recurring_status_skipped",
  },
];

const RecurringPaymentGroups = (
  props: RecurringPaymentGroupsProps,
): React.ReactNode => {
  const { t } = useTranslation();

  return statusGroups.map(({ status, label }) => {
    const group = props.payments.filter((payment) => payment.status === status);
    return group.length === 0 ? null : (
      <Stack key={status} gap="0.25rem">
        <HeadingText tone="secondary" level={props.level}>
          {t("recurring_group", { status: t(label), count: group.length })}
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
