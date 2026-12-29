import { Stack } from "@mantine/core";
import {
  Alert,
  BodyText,
  Button,
  Modal,
  Skeleton,
  TextInput,
} from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useAssignRecurringTransactionsMutation } from "~/hooks/mutations/recurringRules/useAssignRecurringTransactionsMutation";
import { useRecurringPaymentCandidatesQuery } from "~/hooks/queries/useRecurringPaymentCandidatesQuery";
import { IRecurringMonthPayment } from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import RecurringTransactionRow from "../RecurringTransactionRow/RecurringTransactionRow";

const SHOWN_COUNT = 10;

interface LinkRecurringPaymentModalProps {
  payment: IRecurringMonthPayment;
  opened: boolean;
  onClose: () => void;
}

const LinkRecurringPaymentModal = (
  props: LinkRecurringPaymentModalProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, longDateFormat } = useLocale();
  const [search, setSearch] = React.useState("");
  const candidatesQuery = useRecurringPaymentCandidatesQuery({
    recurringRuleID: props.payment.ruleID,
    dueDate: props.payment.dueDate,
    enabled: props.opened,
  });
  const assignMutation = useAssignRecurringTransactionsMutation();

  const candidates = (candidatesQuery.data ?? []).filter((transaction) =>
    (transaction.merchantName ?? "")
      .toLocaleLowerCase()
      .includes(search.trim().toLocaleLowerCase()),
  );

  const renderCandidates = () => {
    if (candidatesQuery.isPending) {
      return <Skeleton height={80} />;
    }
    if (candidatesQuery.isError) {
      return (
        <Alert color="error">{t("recurring_transactions_load_error")}</Alert>
      );
    }
    if (candidates.length === 0) {
      return (
        <BodyText tone="muted" size="sm">
          {t("recurring_no_candidates")}
        </BodyText>
      );
    }

    return (
      <>
        {candidates.slice(0, SHOWN_COUNT).map((transaction) => (
          <RecurringTransactionRow
            key={transaction.id}
            merchantName={transaction.merchantName}
            date={transaction.date}
            amount={transaction.amount}
          >
            <Button
              variant="outline"
              color="primary"
              size="compact-sm"
              disabled={assignMutation.isPending}
              onClick={() =>
                assignMutation.mutate(
                  {
                    recurringRuleID: props.payment.ruleID,
                    transactionIDs: [transaction.id],
                  },
                  { onSuccess: props.onClose },
                )
              }
            >
              {t("recurring_link")}
            </Button>
          </RecurringTransactionRow>
        ))}
        {candidates.length > SHOWN_COUNT && (
          <BodyText tone="muted" size="sm">
            {t("recurring_more_candidates", {
              count: candidates.length - SHOWN_COUNT,
            })}
          </BodyText>
        )}
      </>
    );
  };

  return (
    <Modal
      opened={props.opened}
      onClose={props.onClose}
      title={t("recurring_link_title", {
        name: props.payment.merchantName || t("any_merchant"),
      })}
    >
      <Stack gap="0.5rem">
        <BodyText tone="secondary" size="sm">
          {t("recurring_link_description", {
            date: dayjs(props.payment.dueDate).format(longDateFormat),
            account: props.payment.accountName,
          })}
        </BodyText>
        <TextInput
          label={t("merchant_name")}
          placeholder={t("enter_merchant_name")}
          value={search}
          onChange={(event) => setSearch(event.currentTarget.value)}
        />
        {renderCandidates()}
      </Stack>
    </Modal>
  );
};

export default LinkRecurringPaymentModal;
