import { Stack } from "@mantine/core";
import {
  Alert,
  BodyText,
  Calendar,
  type CalendarItemColor,
  Card,
  HeadingText,
  Skeleton,
} from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { recurringStatusLabels } from "~/helpers/recurringRules";
import { useRecurringMonthPaymentsQuery } from "~/hooks/queries/useRecurringMonthPaymentsQuery";
import {
  IRecurringMonthPayment,
  RecurringPaymentStatus,
  RecurringPaymentStatuses,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import RecurringPaymentGroups from "../RecurringPaymentGroups/RecurringPaymentGroups";

const DATE_FORMAT = "YYYY-MM-DD";

const statusColors: Record<RecurringPaymentStatus, CalendarItemColor> = {
  [RecurringPaymentStatuses.Late]: "error",
  [RecurringPaymentStatuses.Missed]: "error",
  [RecurringPaymentStatuses.Due]: "warning",
  [RecurringPaymentStatuses.Upcoming]: "primary",
  [RecurringPaymentStatuses.Paid]: "success",
  [RecurringPaymentStatuses.Skipped]: "muted",
};

interface RecurringCalendarProps {
  onEdit: (ruleID: string) => void;
  onOpenDetails: (ruleID: string) => void;
}

const RecurringCalendar = (props: RecurringCalendarProps): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, dayjsLocale, longDateFormat } = useLocale();
  const [month, setMonth] = React.useState(() =>
    dayjs().startOf("month").format(DATE_FORMAT),
  );
  const [selectedDate, setSelectedDate] = React.useState<string | null>(null);
  const paymentsQuery = useRecurringMonthPaymentsQuery(month);

  const payments = paymentsQuery.data ?? [];
  const getPayments = (date: string) =>
    payments.filter((payment) => payment.dueDate === date);
  const shownPayments = selectedDate ? getPayments(selectedDate) : payments;

  const getMerchant = (payment: IRecurringMonthPayment) =>
    payment.merchantName || t("any_merchant");

  // Replaces the day's content for screen readers, so it names every payment.
  const getDayLabel = (day: string) => {
    const date = dayjs(day).format(longDateFormat);
    const dayPayments = getPayments(day);
    if (dayPayments.length === 0) {
      return date;
    }

    return t("recurring_calendar_day", {
      date,
      payments: dayPayments
        .map((payment) =>
          t("recurring_calendar_day_payment", {
            merchant: getMerchant(payment),
            status: t(recurringStatusLabels[payment.status]),
          }),
        )
        .join(", "),
    });
  };

  const changeMonth = (date: string) => {
    setMonth(dayjs(date).startOf("month").format(DATE_FORMAT));
    setSelectedDate(null);
  };

  const renderPayments = () => {
    if (paymentsQuery.isPending) {
      return <Skeleton height={100} />;
    }
    if (paymentsQuery.isError) {
      return <Alert color="error">{t("recurring_calendar_load_error")}</Alert>;
    }
    if (shownPayments.length === 0) {
      return (
        <BodyText tone="muted" size="sm" ta="center" p="1rem">
          {t(
            selectedDate
              ? "recurring_calendar_no_payments_on_day"
              : "recurring_calendar_no_payments",
          )}
        </BodyText>
      );
    }

    return (
      <RecurringPaymentGroups
        payments={shownPayments}
        level={6}
        onEdit={props.onEdit}
        onOpenDetails={props.onOpenDetails}
      />
    );
  };

  return (
    <Stack gap="0.75rem">
      <Card>
        <Calendar
          date={month}
          onDateChange={changeMonth}
          locale={dayjsLocale}
          previousLabel={t("recurring_calendar_previous")}
          nextLabel={t("recurring_calendar_next")}
          getDayAriaLabel={getDayLabel}
          selectedDate={selectedDate}
          onDayClick={(date) =>
            setSelectedDate((current) => (current === date ? null : date))
          }
          getDayItems={(date) =>
            getPayments(date).map((payment) => ({
              id: payment.ruleID,
              label: getMerchant(payment),
              color: statusColors[payment.status],
              struckThrough:
                payment.status === RecurringPaymentStatuses.Skipped,
            }))
          }
          getMoreItemsLabel={(count) => t("recurring_calendar_more", { count })}
        />
      </Card>
      <HeadingText tone="heading" level={5}>
        {selectedDate
          ? t("recurring_due_on", {
              date: dayjs(selectedDate).format(longDateFormat),
            })
          : dayjs(month).locale(dayjsLocale).format("MMMM YYYY")}
      </HeadingText>
      {renderPayments()}
    </Stack>
  );
};

export default RecurringCalendar;
