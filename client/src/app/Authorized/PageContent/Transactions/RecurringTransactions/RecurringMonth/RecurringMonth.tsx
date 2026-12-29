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
import { IRecurringMonthPayment } from "~/models/recurringRule";
import RecurringMonthTotal from "../RecurringMonthTotal/RecurringMonthTotal";
import RecurringPaymentGroups from "../RecurringPaymentGroups/RecurringPaymentGroups";

interface RecurringMonthProps {
  onEdit: (ruleID: string) => void;
  onOpenDetails: (ruleID: string) => void;
}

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
  ): React.ReactNode => (
    <RecurringPaymentGroups
      payments={payments}
      level={level}
      onEdit={props.onEdit}
      onOpenDetails={props.onOpenDetails}
    />
  );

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
