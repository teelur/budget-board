import { Button } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useSkipRecurringPaymentMutation } from "~/hooks/mutations/recurringRules/useSkipRecurringPaymentMutation";
import {
  IRecurringPayment,
  RecurringPaymentStatuses,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";

interface SkipRecurringPaymentButtonProps {
  ruleID: string;
  payment: IRecurringPayment;
}

const SkipRecurringPaymentButton = (
  props: SkipRecurringPaymentButtonProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, longDateFormat } = useLocale();
  const skipMutation = useSkipRecurringPaymentMutation();
  const isSkipped = props.payment.status === RecurringPaymentStatuses.Skipped;

  return (
    <Button
      variant="ghost"
      color="primary"
      size="compact-xs"
      loading={skipMutation.isPending}
      aria-label={t(
        isSkipped ? "recurring_undo_skip_payment" : "recurring_skip_payment",
        { date: dayjs(props.payment.dueDate).format(longDateFormat) },
      )}
      onClick={() =>
        skipMutation.mutate({
          recurringRuleID: props.ruleID,
          dueDate: props.payment.dueDate,
          isSkipped: !isSkipped,
        })
      }
    >
      {isSkipped ? t("recurring_undo_skip") : t("skip")}
    </Button>
  );
};

export default SkipRecurringPaymentButton;
