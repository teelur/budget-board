import { Group } from "@mantine/core";
import { BodyText, Button } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import RecurringPaymentStatusBadge from "~/components/RecurringPaymentStatusBadge/RecurringPaymentStatusBadge";
import {
  IRecurringPayment,
  RecurringPaymentStatuses,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import SkipRecurringPaymentButton from "../SkipRecurringPaymentButton/SkipRecurringPaymentButton";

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

  const date = dayjs(props.payment.dueDate).format(longDateFormat);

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
        <SkipRecurringPaymentButton
          ruleID={props.ruleID}
          payment={props.payment}
        />
      ) : null}
    </Group>
  );
};

export default RecurringRulePayment;
