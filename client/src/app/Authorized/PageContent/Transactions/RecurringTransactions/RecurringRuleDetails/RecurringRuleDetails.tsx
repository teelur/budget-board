import { Stack } from "@mantine/core";
import { CollapsibleCard, Drawer, HeadingText } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { IRecurringRuleResponse } from "~/models/recurringRule";
import RecurringRuleMatches from "../RecurringRuleMatches/RecurringRuleMatches";
import RecurringRuleTransactions from "../RecurringRuleTransactions/RecurringRuleTransactions";

interface RecurringRuleDetailsProps {
  rule: IRecurringRuleResponse | undefined;
  opened: boolean;
  onClose: () => void;
}

const RecurringRuleDetails = (
  props: RecurringRuleDetailsProps,
): React.ReactNode => {
  const { t } = useTranslation();

  return (
    <Drawer
      opened={props.opened && props.rule !== undefined}
      onClose={props.onClose}
      position="right"
      size="md"
      title={props.rule?.merchantName || t("any_merchant")}
    >
      {props.rule && (
        <Stack gap="0.5rem">
          {props.rule.isActive && (
            <CollapsibleCard
              title={
                <HeadingText tone="heading" level={5}>
                  {t("recurring_past_matches")}
                </HeadingText>
              }
            >
              <RecurringRuleMatches ruleID={props.rule.id} />
            </CollapsibleCard>
          )}
          <CollapsibleCard
            title={
              <HeadingText tone="heading" level={5}>
                {t("recurring_linked_transactions")}
              </HeadingText>
            }
          >
            <RecurringRuleTransactions rule={props.rule} />
          </CollapsibleCard>
        </Stack>
      )}
    </Drawer>
  );
};

export default RecurringRuleDetails;
