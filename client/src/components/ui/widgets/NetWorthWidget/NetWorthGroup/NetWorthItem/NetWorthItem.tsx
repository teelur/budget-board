import { Group } from "@mantine/core";
import { AmountText, BodyText } from "@teelur/budget-board-ui";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import React from "react";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";

interface NetWorthItemProps {
  title: string;
  totalBalance: number;
  isTotal?: boolean;
}

const NetWorthItem = (props: NetWorthItemProps): React.ReactNode => {
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const { intlLocale } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();

  return (
    <Group justify="space-between" align="center" wrap="nowrap" gap="0.25rem">
      <BodyText tone="primary" size="md" fw={props.isTotal ? 700 : 400}>
        {props.title}
      </BodyText>
      <AmountText
        amount={props.totalBalance}
        size="md"
        fw={props.isTotal ? 700 : undefined}
        isSensitive={isPrivacyModeEnabled}
        locale={intlLocale}
        currency={preferredCurrency}
        decimalPlaces={decimalPlaces}
      />
    </Group>
  );
};

export default NetWorthItem;
