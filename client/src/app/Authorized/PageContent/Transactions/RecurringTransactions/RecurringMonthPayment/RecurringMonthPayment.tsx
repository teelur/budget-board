import { Group, Stack } from "@mantine/core";
import { useDisclosure } from "@mantine/hooks";
import { BodyText, Button, Card } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import RecurringAmountRange from "~/components/RecurringAmountRange/RecurringAmountRange";
import {
  IRecurringMonthPayment,
  RecurringPaymentStatuses,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import LinkRecurringPaymentModal from "../LinkRecurringPaymentModal/LinkRecurringPaymentModal";
import RecurringAmount from "../RecurringAmount/RecurringAmount";
import SkipRecurringPaymentButton from "../SkipRecurringPaymentButton/SkipRecurringPaymentButton";

interface RecurringMonthPaymentProps {
  payment: IRecurringMonthPayment;
  onEdit: () => void;
  onOpenDetails: () => void;
}

const RecurringMonthPayment = (
  props: RecurringMonthPaymentProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, longDateFormat } = useLocale();
  const [linkOpened, { open: openLink, close: closeLink }] =
    useDisclosure(false);

  const { payment } = props;
  const isPaid = payment.status === RecurringPaymentStatuses.Paid;
  const isSkipped = payment.status === RecurringPaymentStatuses.Skipped;

  return (
    <Card>
      <Stack gap="0.25rem">
        <Group justify="space-between" align="flex-start" wrap="nowrap">
          <Stack gap="0.125rem" miw={0}>
            <BodyText tone="primary" size="md" fw={500}>
              {payment.merchantName || t("any_merchant")}
            </BodyText>
            <BodyText tone="secondary" size="sm">
              {payment.paidDate
                ? t("recurring_paid_on", {
                    date: dayjs(payment.paidDate).format(longDateFormat),
                  })
                : t("recurring_due_on", {
                    date: dayjs(payment.dueDate).format(longDateFormat),
                  })}{" "}
              · {payment.accountName}
            </BodyText>
            {payment.gracePeriodEndDate && (
              <BodyText tone="secondary" size="sm">
                {t("recurring_grace_period_ends", {
                  date: dayjs(payment.gracePeriodEndDate).format(
                    longDateFormat,
                  ),
                })}
              </BodyText>
            )}
          </Stack>
          <Stack gap="0.125rem" align="flex-end">
            <RecurringAmount amount={payment.amount} size="md" />
            <RecurringAmountRange range={payment} />
          </Stack>
        </Group>
        {payment.hasUnlinkedMatch && (
          <BodyText tone="secondary" size="sm">
            {t("recurring_unlinked_match")}
          </BodyText>
        )}
        <Group gap="0.25rem">
          {payment.hasUnlinkedMatch ? (
            <Button
              variant="filled"
              color="primary"
              size="compact-xs"
              onClick={props.onOpenDetails}
            >
              {t("recurring_review_unlinked_match")}
            </Button>
          ) : (
            !isPaid && (
              <>
                {!isSkipped && (
                  <Button
                    variant="ghost"
                    color="primary"
                    size="compact-xs"
                    onClick={openLink}
                  >
                    {t("recurring_link_transaction")}
                  </Button>
                )}
                <SkipRecurringPaymentButton
                  ruleID={payment.ruleID}
                  payment={payment}
                />
              </>
            )
          )}
          <Button
            variant="ghost"
            color="primary"
            size="compact-xs"
            onClick={props.onEdit}
          >
            {t("edit")}
          </Button>
          {!payment.hasUnlinkedMatch && (
            <Button
              variant="ghost"
              color="primary"
              size="compact-xs"
              onClick={props.onOpenDetails}
            >
              {t("recurring_details")}
            </Button>
          )}
        </Group>
      </Stack>
      <LinkRecurringPaymentModal
        payment={payment}
        opened={linkOpened}
        onClose={closeLink}
      />
    </Card>
  );
};

export default RecurringMonthPayment;
