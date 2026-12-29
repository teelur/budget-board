import { Stack } from "@mantine/core";
import {
  ActionIcon,
  Alert,
  BodyText,
  Button,
  Skeleton,
  Tooltip,
} from "@teelur/budget-board-ui";
import { CheckIcon, XIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { useAssignRecurringTransactionsMutation } from "~/hooks/mutations/recurringRules/useAssignRecurringTransactionsMutation";
import { useExcludeRecurringTransactionsMutation } from "~/hooks/mutations/recurringRules/useExcludeRecurringTransactionsMutation";
import { useRecurringRuleMatchesQuery } from "~/hooks/queries/useRecurringRuleMatchesQuery";
import {
  IRecurringRuleMatch,
  RecurringMatchReason,
  RecurringMatchReasons,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import RecurringTransactionRow from "../RecurringTransactionRow/RecurringTransactionRow";

interface RecurringRuleMatchesProps {
  ruleID: string;
}

const reasonTranslationKeys: Record<RecurringMatchReason, string> = {
  [RecurringMatchReasons.Clear]: "recurring_match_clear",
  [RecurringMatchReasons.DifferentDate]: "recurring_match_different_date",
  [RecurringMatchReasons.UnusualAmount]: "recurring_match_unusual_amount",
  [RecurringMatchReasons.SimilarMerchant]: "recurring_match_similar_merchant",
  [RecurringMatchReasons.AnyMerchant]: "recurring_match_any_merchant",
  [RecurringMatchReasons.Ambiguous]: "recurring_match_ambiguous",
};

const RecurringRuleMatches = (
  props: RecurringRuleMatchesProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, longDateFormat } = useLocale();
  const matchesQuery = useRecurringRuleMatchesQuery({
    recurringRuleID: props.ruleID,
  });
  const assignMutation = useAssignRecurringTransactionsMutation();
  const excludeMutation = useExcludeRecurringTransactionsMutation();

  const matches = matchesQuery.data ?? [];
  const clearMatches = matches.filter((match) => match.isClearMatch);
  const reviewMatches = matches.filter((match) => !match.isClearMatch);
  const isPending = assignMutation.isPending || excludeMutation.isPending;

  const assign = (items: IRecurringRuleMatch[]) =>
    assignMutation.mutate({
      recurringRuleID: props.ruleID,
      transactionIDs: items.map((match) => match.transactionID),
    });

  const renderMatch = (match: IRecurringRuleMatch) => (
    <RecurringTransactionRow
      key={match.transactionID}
      merchantName={match.merchantName}
      date={match.date}
      amount={match.amount}
      description={t(reasonTranslationKeys[match.reason], {
        date: dayjs(match.dueDate).format(longDateFormat),
      })}
    >
      <Tooltip label={t("recurring_accept_match")}>
        <ActionIcon
          variant="filled"
          color="primary"
          size="compact-sm"
          disabled={isPending}
          aria-label={t("recurring_accept_match")}
          onClick={() => assign([match])}
        >
          <CheckIcon size="1rem" />
        </ActionIcon>
      </Tooltip>
      <Tooltip label={t("recurring_reject_match")}>
        <ActionIcon
          variant="outline"
          color="error"
          size="compact-sm"
          disabled={isPending}
          aria-label={t("recurring_reject_match")}
          onClick={() =>
            excludeMutation.mutate({
              recurringRuleID: props.ruleID,
              transactionIDs: [match.transactionID],
            })
          }
        >
          <XIcon size="1rem" />
        </ActionIcon>
      </Tooltip>
    </RecurringTransactionRow>
  );

  if (matchesQuery.isPending) {
    return <Skeleton height={80} />;
  }
  if (matchesQuery.isError) {
    return <Alert color="error">{t("recurring_matches_load_error")}</Alert>;
  }
  if (matches.length === 0) {
    return (
      <BodyText tone="muted" size="sm">
        {t("recurring_no_past_matches")}
      </BodyText>
    );
  }

  return (
    <Stack gap="0.75rem">
      {clearMatches.length > 0 && (
        <Stack gap="0.5rem">
          <BodyText tone="primary" size="sm" fw={600}>
            {t("recurring_clear_matches")}
          </BodyText>
          {clearMatches.map(renderMatch)}
          <Button
            variant="filled"
            color="primary"
            size="compact-sm"
            fullWidth
            loading={assignMutation.isPending}
            disabled={isPending}
            onClick={() => assign(clearMatches)}
          >
            {t("recurring_link_clear_matches", {
              count: clearMatches.length,
            })}
          </Button>
        </Stack>
      )}
      {reviewMatches.length > 0 && (
        <Stack gap="0.5rem">
          <BodyText tone="primary" size="sm" fw={600}>
            {t("recurring_review_matches")}
          </BodyText>
          {reviewMatches.map(renderMatch)}
        </Stack>
      )}
    </Stack>
  );
};

export default RecurringRuleMatches;
