import { Group, Stack } from "@mantine/core";
import {
  ActionIcon,
  AmountText,
  Badge,
  BodyText,
  Card,
  Tooltip,
} from "@teelur/budget-board-ui";
import { useDisclosure } from "@mantine/hooks";
import { ListIcon, PencilIcon, TrashIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import RecurringAmountRange from "~/components/RecurringAmountRange/RecurringAmountRange";
import { getRecurringCadenceLabel } from "~/helpers/recurringRules";
import {
  IRecurringRuleResponse,
  RecurringAmountModes,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import DeleteRecurringRuleModal from "../DeleteRecurringRuleModal/DeleteRecurringRuleModal";
import RecurringRuleAmountUpdate from "../RecurringRuleAmountUpdate/RecurringRuleAmountUpdate";
import RecurringRulePayment from "../RecurringRulePayment/RecurringRulePayment";

interface RecurringRuleCardProps {
  rule: IRecurringRuleResponse;
  onEdit: () => void;
  onOpenDetails: () => void;
}

const RecurringRuleCard = (props: RecurringRuleCardProps): React.ReactNode => {
  const { t } = useTranslation();
  const { intlLocale } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const [deleteOpened, { open: openDelete, close: closeDelete }] =
    useDisclosure(false);
  const category =
    props.rule.subcategory ?? props.rule.category ?? t("any_category");
  const hasUnsupportedCadence = props.rule.cadence.unsupported === true;

  return (
    <Card>
      <Group justify="space-between" align="flex-start" wrap="nowrap">
        <Stack gap="0.25rem" miw={0}>
          <Group gap="0.5rem">
            <BodyText tone="primary" size="md" fw={500}>
              {props.rule.merchantName || t("any_merchant")}
            </BodyText>
            <Badge variant="outline" color="primary" size="xs">
              {getRecurringCadenceLabel(props.rule.cadence, t)}
            </Badge>
            {!props.rule.isActive && (
              <Badge variant="filled" color="error" size="xs">
                {t("inactive")}
              </Badge>
            )}
          </Group>
          <BodyText tone="secondary" size="sm">
            {props.rule.accountName} · {category}
          </BodyText>
          <Group gap="0.25rem 0.75rem">
            <BodyText tone="secondary" size="sm">
              {props.rule.amountMode === RecurringAmountModes.Automatic
                ? t("recurring_estimate")
                : t("recurring_amount")}
            </BodyText>
            <AmountText
              amount={props.rule.estimatedAmount}
              size="sm"
              disableStatusColor
              isSensitive={isPrivacyModeEnabled}
              locale={intlLocale}
              currency={preferredCurrency}
              decimalPlaces={decimalPlaces}
            />
            <RecurringAmountRange range={props.rule} />
            <BodyText tone="secondary" size="sm">
              {t("recurring_matched_transactions", {
                count: props.rule.matchedTransactionCount,
              })}
            </BodyText>
          </Group>
          {props.rule.changedAmount !== null && !hasUnsupportedCadence && (
            <RecurringRuleAmountUpdate
              rule={props.rule}
              changedAmount={props.rule.changedAmount}
            />
          )}
          {props.rule.payments.map((payment) => (
            <RecurringRulePayment
              key={payment.dueDate}
              ruleID={props.rule.id}
              payment={payment}
              onReviewMatches={props.onOpenDetails}
            />
          ))}
        </Stack>
        <Group gap="0.25rem" wrap="nowrap" style={{ alignSelf: "stretch" }}>
          {!hasUnsupportedCadence && (
            <Tooltip label={t("recurring_details")}>
              <ActionIcon
                variant="outline"
                color="primary"
                size="compact-sm"
                h="100%"
                aria-label={t("recurring_details")}
                onClick={props.onOpenDetails}
              >
                <ListIcon size="1rem" />
              </ActionIcon>
            </Tooltip>
          )}
          <Tooltip
            label={
              hasUnsupportedCadence
                ? t("recurring_cadence_unsupported_edit")
                : t("edit")
            }
          >
            <ActionIcon
              variant="outline"
              color="primary"
              size="compact-sm"
              disabled={hasUnsupportedCadence}
              h="100%"
              aria-label={t("edit")}
              onClick={props.onEdit}
            >
              <PencilIcon size="1rem" />
            </ActionIcon>
          </Tooltip>
          <Tooltip label={t("delete")}>
            <ActionIcon
              variant="filled"
              color="error"
              size="compact-sm"
              h="100%"
              aria-label={t("delete")}
              onClick={openDelete}
            >
              <TrashIcon size="1rem" />
            </ActionIcon>
          </Tooltip>
        </Group>
      </Group>
      <DeleteRecurringRuleModal
        rule={props.rule}
        opened={deleteOpened}
        onClose={closeDelete}
      />
    </Card>
  );
};

export default RecurringRuleCard;
