import { Stack } from "@mantine/core";
import {
  ActionIcon,
  Alert,
  BodyText,
  Button,
  Skeleton,
  Tooltip,
  ValueChart,
} from "@teelur/budget-board-ui";
import { Link2OffIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { SignDisplay } from "~/helpers/currency";
import { useUnassignRecurringTransactionMutation } from "~/hooks/mutations/recurringRules/useUnassignRecurringTransactionMutation";
import { useRecurringRuleTransactionsQuery } from "~/hooks/queries/useRecurringRuleTransactionsQuery";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import { IRecurringRuleResponse } from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import RecurringTransactionRow from "../RecurringTransactionRow/RecurringTransactionRow";

const SHOWN_COUNT = 5;
const AMOUNT_KEY = "amount";

interface RecurringRuleTransactionsProps {
  rule: IRecurringRuleResponse;
}

const RecurringRuleTransactions = (
  props: RecurringRuleTransactionsProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, dateFormat } = useLocale();
  const formatSensitiveAmount = useSensitiveAmountFormatter();
  const [isAllShown, setIsAllShown] = React.useState(false);
  const transactionsQuery = useRecurringRuleTransactionsQuery(props.rule.id);
  const unassignMutation = useUnassignRecurringTransactionMutation();

  if (transactionsQuery.isPending) {
    return <Skeleton height={80} />;
  }
  if (transactionsQuery.isError) {
    return (
      <Alert color="error">{t("recurring_transactions_load_error")}</Alert>
    );
  }

  const transactions = transactionsQuery.data;
  if (transactions.length === 0) {
    return (
      <BodyText tone="muted" size="sm">
        {t("recurring_no_linked_transactions")}
      </BodyText>
    );
  }

  // Expenses are shown as positive amounts, so a higher point is always a larger payment.
  const sign = props.rule.amount < 0 ? -1 : 1;

  return (
    <Stack gap="0.5rem">
      {transactions.length > 1 && (
        <ValueChart
          ariaLabel={t("recurring_amount_history")}
          height={180}
          data={transactions.toReversed().map((transaction) => ({
            date: dayjs(transaction.date).format(dateFormat),
            [AMOUNT_KEY]: transaction.amount * sign,
          }))}
          series={[{ key: AMOUNT_KEY, label: t("amount") }]}
          formatValue={(value) =>
            formatSensitiveAmount(value, SignDisplay.Auto)
          }
        />
      )}
      {(isAllShown ? transactions : transactions.slice(0, SHOWN_COUNT)).map(
        (transaction) => (
          <RecurringTransactionRow
            key={transaction.id}
            merchantName={transaction.merchantName}
            date={transaction.date}
            amount={transaction.amount}
          >
            <Tooltip label={t("remove_recurring_rule")}>
              <ActionIcon
                variant="outline"
                color="error"
                size="compact-sm"
                disabled={unassignMutation.isPending}
                aria-label={t("remove_recurring_rule")}
                onClick={() => unassignMutation.mutate(transaction.id)}
              >
                <Link2OffIcon size="1rem" />
              </ActionIcon>
            </Tooltip>
          </RecurringTransactionRow>
        ),
      )}
      {!isAllShown && transactions.length > SHOWN_COUNT && (
        <Button
          variant="ghost"
          color="primary"
          size="compact-sm"
          onClick={() => setIsAllShown(true)}
        >
          {t("recurring_show_all", { count: transactions.length })}
        </Button>
      )}
    </Stack>
  );
};

export default RecurringRuleTransactions;
