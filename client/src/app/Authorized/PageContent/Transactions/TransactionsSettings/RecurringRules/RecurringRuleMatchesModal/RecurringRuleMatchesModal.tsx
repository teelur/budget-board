import { Group, Stack } from "@mantine/core";
import {
  ActionIcon,
  Alert,
  AmountText,
  BodyText,
  Button,
  Card,
  Modal,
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
  IRecurringRuleResponse,
  RecurringMatchReason,
  RecurringMatchReasons,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

interface RecurringRuleMatchesModalProps {
  rule: IRecurringRuleResponse;
  opened: boolean;
  onClose: () => void;
}

const reasonTranslationKeys: Record<RecurringMatchReason, string> = {
  [RecurringMatchReasons.Clear]: "recurring_match_clear",
  [RecurringMatchReasons.DifferentDate]: "recurring_match_different_date",
  [RecurringMatchReasons.UnusualAmount]: "recurring_match_unusual_amount",
  [RecurringMatchReasons.SimilarMerchant]: "recurring_match_similar_merchant",
  [RecurringMatchReasons.AnyMerchant]: "recurring_match_any_merchant",
  [RecurringMatchReasons.Ambiguous]: "recurring_match_ambiguous",
};

const RecurringRuleMatchesModal = (
  props: RecurringRuleMatchesModalProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, longDateFormat, intlLocale } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const matchesQuery = useRecurringRuleMatchesQuery({
    recurringRuleID: props.rule.id,
    enabled: props.opened,
  });
  const assignMutation = useAssignRecurringTransactionsMutation();
  const excludeMutation = useExcludeRecurringTransactionsMutation();

  const matches = matchesQuery.data ?? [];
  const clearMatches = matches.filter((match) => match.isClearMatch);
  const reviewMatches = matches.filter((match) => !match.isClearMatch);
  const isPending = assignMutation.isPending || excludeMutation.isPending;

  const assign = (items: IRecurringRuleMatch[]) =>
    assignMutation.mutate({
      recurringRuleID: props.rule.id,
      transactionIDs: items.map((match) => match.transactionID),
    });

  const renderMatch = (match: IRecurringRuleMatch) => (
    <Card key={match.transactionID}>
      <Group justify="space-between" wrap="nowrap">
        <Stack gap="0.25rem" miw={0}>
          <BodyText tone="primary" size="sm" fw={500}>
            {match.merchantName || t("no_merchant")}
          </BodyText>
          <Group gap="0.5rem">
            <BodyText tone="secondary" size="sm">
              {dayjs(match.date).format(longDateFormat)}
            </BodyText>
            <AmountText
              amount={match.amount}
              size="sm"
              isSensitive={isPrivacyModeEnabled}
              locale={intlLocale}
              currency={preferredCurrency}
              decimalPlaces={decimalPlaces}
            />
          </Group>
          <BodyText tone="muted" size="sm">
            {t(reasonTranslationKeys[match.reason], {
              date: dayjs(match.dueDate).format(longDateFormat),
            })}
          </BodyText>
        </Stack>
        <Group gap="0.25rem" wrap="nowrap">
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
                  recurringRuleID: props.rule.id,
                  transactionIDs: [match.transactionID],
                })
              }
            >
              <XIcon size="1rem" />
            </ActionIcon>
          </Tooltip>
        </Group>
      </Group>
    </Card>
  );

  return (
    <Modal
      opened={props.opened}
      onClose={props.onClose}
      title={t("recurring_past_matches_title", {
        name: props.rule.merchantName || t("any_merchant"),
      })}
    >
      <Stack gap="0.75rem">
        {matchesQuery.isPending ? (
          <Skeleton height={80} />
        ) : matchesQuery.isError ? (
          <Alert color="error">{t("recurring_matches_load_error")}</Alert>
        ) : matches.length === 0 ? (
          <BodyText tone="muted" size="sm">
            {t("recurring_no_past_matches")}
          </BodyText>
        ) : (
          <>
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
          </>
        )}
      </Stack>
    </Modal>
  );
};

export default RecurringRuleMatchesModal;
