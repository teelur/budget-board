import { Group } from "@mantine/core";
import { BodyText, Button } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import RecurringPaymentStatusBadge from "~/components/RecurringPaymentStatusBadge/RecurringPaymentStatusBadge";
import { useSkipRecurringPaymentMutation } from "~/hooks/mutations/recurringRules/useSkipRecurringPaymentMutation";
import {
  IRecurringPayment,
  RecurringPaymentStatuses,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";

interface RecurringRulePaymentProps {
  ruleID: string;
  payment: IRecurringPayment;
  onReviewMatches: () => void;
}

const RecurringRulePayment = (
  props: RecurringRulePaymentProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, longDateFormat } = useLocale();
  const skipMutation = useSkipRecurringPaymentMutation();

  const date = dayjs(props.payment.dueDate).format(longDateFormat);
  const isSkipped = props.payment.status === RecurringPaymentStatuses.Skipped;

  return (
    <Group gap="0.25rem 0.5rem">
      <RecurringPaymentStatusBadge status={props.payment.status} />
      <BodyText tone="secondary" size="sm">
        {date}
      </BodyText>
      {props.payment.hasUnlinkedMatch ? (
        <>
          <BodyText tone="secondary" size="sm">
            {t("recurring_unlinked_match")}
          </BodyText>
          <Button
            variant="ghost"
            color="primary"
            size="compact-xs"
            onClick={props.onReviewMatches}
          >
            {t("recurring_review_unlinked_match")}
          </Button>
        </>
      ) : props.payment.status !== RecurringPaymentStatuses.Paid ? (
        <Button
          variant="ghost"
          color="primary"
          size="compact-xs"
          loading={skipMutation.isPending}
          aria-label={t(
            isSkipped
              ? "recurring_undo_skip_payment"
              : "recurring_skip_payment",
            { date },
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
      ) : null}
    </Group>
  );
};

export default RecurringRulePayment;
