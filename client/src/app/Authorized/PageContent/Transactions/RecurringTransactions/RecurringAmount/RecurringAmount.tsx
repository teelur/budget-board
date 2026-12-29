import { AmountText } from "@teelur/budget-board-ui";
import React from "react";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

interface RecurringAmountProps {
  amount: number;
  size?: "sm" | "md" | "lg";
}

const RecurringAmount = (props: RecurringAmountProps): React.ReactNode => {
  const { intlLocale } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const { isPrivacyModeEnabled } = usePrivacyMode();

  return (
    <AmountText
      amount={props.amount}
      size={props.size ?? "sm"}
      isSensitive={isPrivacyModeEnabled}
      locale={intlLocale}
      currency={preferredCurrency}
      decimalPlaces={decimalPlaces}
    />
  );
};

export default RecurringAmount;
