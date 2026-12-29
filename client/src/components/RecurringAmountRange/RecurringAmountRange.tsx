import { BodyText } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { convertNumberToCurrency, SignDisplay } from "~/helpers/currency";
import { IRecurringAmountRange } from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

interface RecurringAmountRangeProps {
  range: IRecurringAmountRange;
}

const RecurringAmountRange = (
  props: RecurringAmountRangeProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { intlLocale } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const { isPrivacyModeEnabled } = usePrivacyMode();

  if (
    isPrivacyModeEnabled ||
    props.range.smallestAmount === props.range.largestAmount
  ) {
    return null;
  }

  const formatAmount = (amount: number): string =>
    convertNumberToCurrency(
      amount,
      decimalPlaces,
      preferredCurrency,
      SignDisplay.Never,
      intlLocale,
    );

  return (
    <BodyText tone="secondary" size="sm">
      {t(
        props.range.isRangeFromHistory
          ? "recurring_likely_range"
          : "recurring_rough_range",
        {
          smallest: formatAmount(props.range.smallestAmount),
          largest: formatAmount(props.range.largestAmount),
        },
      )}
    </BodyText>
  );
};

export default RecurringAmountRange;
