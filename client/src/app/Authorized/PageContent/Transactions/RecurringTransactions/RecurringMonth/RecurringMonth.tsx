import { SimpleGrid, Stack } from "@mantine/core";
import {
  Alert,
  BodyText,
  HeadingText,
  Skeleton,
} from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useRecurringMonthPaymentsQuery } from "~/hooks/queries/useRecurringMonthPaymentsQuery";
import {
  IRecurringMonthPayment,
  RecurringPaymentStatuses,
} from "~/models/recurringRule";
import RecurringMonthPayment from "../RecurringMonthPayment/RecurringMonthPayment";
import RecurringMonthTotal from "../RecurringMonthTotal/RecurringMonthTotal";

interface RecurringMonthProps {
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

const RecurringMonth = (props: RecurringMonthProps): React.ReactNode => {
  const { t } = useTranslation();
  const paymentsQuery = useRecurringMonthPaymentsQuery();

  if (paymentsQuery.isPending) {
    return <Skeleton height={200} />;
  }
  if (paymentsQuery.isError) {
    return <Alert color="error">{t("recurring_month_load_error")}</Alert>;
  }
  if (paymentsQuery.data.length === 0) {
    return (
      <BodyText tone="muted" size="sm" ta="center" p="1rem">
        {t("recurring_no_payments")}
      </BodyText>
    );
  }

  const budgeted = paymentsQuery.data.filter(
    (payment) => !payment.isOutsideBudgets,
  );
  const outsideBudgets = paymentsQuery.data.filter(
    (payment) => payment.isOutsideBudgets,
  );

  const renderGroups = (
    payments: IRecurringMonthPayment[],
    level: 5 | 6,
  ): React.ReactNode =>
    statusGroups.map(({ status, label }) => {
      const group = payments.filter((payment) => payment.status === status);
      return group.length === 0 ? null : (
        <Stack key={status} gap="0.25rem">
          <HeadingText tone="secondary" level={level}>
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

  return (
    <Stack gap="0.75rem">
      <SimpleGrid cols={2} spacing="0.5rem">
        <RecurringMonthTotal
          label={t("recurring_money_in")}
          paidLabel={t("recurring_received_so_far")}
          payments={budgeted.filter((payment) => payment.amount > 0)}
        />
        <RecurringMonthTotal
          label={t("recurring_money_out")}
          paidLabel={t("recurring_paid_so_far")}
          payments={budgeted.filter((payment) => payment.amount < 0)}
        />
      </SimpleGrid>
      {renderGroups(budgeted, 5)}
      {outsideBudgets.length > 0 && (
        <Stack gap="0.5rem">
          <Stack gap="0.125rem">
            <HeadingText tone="heading" level={5}>
              {t("recurring_transfers")}
            </HeadingText>
            <BodyText tone="secondary" size="sm">
              {t("recurring_transfers_description")}
            </BodyText>
          </Stack>
          {renderGroups(outsideBudgets, 6)}
        </Stack>
      )}
    </Stack>
  );
};

export default RecurringMonth;
