import { Group } from "@mantine/core";
import { AmountText, BodyText, Button } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useUpdateRecurringRuleMutation } from "~/hooks/mutations/recurringRules/useUpdateRecurringRuleMutation";
import { IRecurringRuleResponse } from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

interface RecurringRuleAmountUpdateProps {
  rule: IRecurringRuleResponse;
  changedAmount: number;
}

const RecurringRuleAmountUpdate = (
  props: RecurringRuleAmountUpdateProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { intlLocale } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const updateMutation = useUpdateRecurringRuleMutation();

  const updateAmount = () => {
    const { rule } = props;
    updateMutation.mutate({
      id: rule.id,
      accountID: rule.accountID,
      merchantName: rule.merchantName,
      category: rule.category,
      subcategory: rule.subcategory,
      cadence: rule.cadence,
      startDate: rule.startDate,
      endDate: rule.endDate,
      isActive: rule.isActive,
      amountMode: rule.amountMode,
      gracePeriodDays: rule.gracePeriodDays,
      amount: props.changedAmount,
    });
  };

  return (
    <Group gap="0.5rem">
      <BodyText tone="secondary" size="sm">
        {t("recurring_last_payment")}
      </BodyText>
      <AmountText
        amount={props.changedAmount}
        size="sm"
        disableStatusColor
        isSensitive={isPrivacyModeEnabled}
        locale={intlLocale}
        currency={preferredCurrency}
        decimalPlaces={decimalPlaces}
      />
      <Button
        variant="outline"
        color="primary"
        size="compact-xs"
        loading={updateMutation.isPending}
        onClick={updateAmount}
      >
        {t("recurring_update_amount")}
      </Button>
    </Group>
  );
};

export default RecurringRuleAmountUpdate;
