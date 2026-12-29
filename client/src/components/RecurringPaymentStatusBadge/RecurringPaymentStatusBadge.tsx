import { Badge } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import {
  RecurringPaymentStatus,
  RecurringPaymentStatuses,
} from "~/models/recurringRule";

interface RecurringPaymentStatusBadgeProps {
  status: RecurringPaymentStatus;
}

const RecurringPaymentStatusBadge = (
  props: RecurringPaymentStatusBadgeProps,
): React.ReactNode => {
  const { t } = useTranslation();

  switch (props.status) {
    case RecurringPaymentStatuses.Paid:
      return (
        <Badge variant="light" color="success" size="xs">
          {t("recurring_status_paid")}
        </Badge>
      );
    case RecurringPaymentStatuses.Due:
      return (
        <Badge variant="filled" color="warning" size="xs">
          {t("recurring_status_due")}
        </Badge>
      );
    case RecurringPaymentStatuses.Late:
      return (
        <Badge variant="filled" color="error" size="xs">
          {t("recurring_status_late")}
        </Badge>
      );
    case RecurringPaymentStatuses.Missed:
      return (
        <Badge variant="light" color="error" size="xs">
          {t("recurring_status_missed")}
        </Badge>
      );
    case RecurringPaymentStatuses.Skipped:
      return (
        <Badge variant="outline" color="secondary" size="xs">
          {t("recurring_status_skipped")}
        </Badge>
      );
    case RecurringPaymentStatuses.Upcoming:
      return (
        <Badge variant="light" color="primary" size="xs">
          {t("recurring_status_upcoming")}
        </Badge>
      );
  }
};

export default RecurringPaymentStatusBadge;
