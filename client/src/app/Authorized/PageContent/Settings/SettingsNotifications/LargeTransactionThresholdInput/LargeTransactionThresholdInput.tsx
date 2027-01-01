import { NumberInput } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { getCurrencySymbol } from "~/helpers/currency";
import { useUpdateUserSettingsMutation } from "~/hooks/mutations/userSettings/useUpdateUserSettingsMutation";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

const LargeTransactionThresholdInput = (): React.ReactNode => {
  const { t } = useTranslation();
  const { largeTransactionThreshold, preferredCurrency, decimalPlaces } =
    useUserSettings();
  const updateUserSettingsMutation = useUpdateUserSettingsMutation();
  const [input, setInput] = React.useState<number | string>(
    largeTransactionThreshold ?? "",
  );
  const [error, setError] = React.useState<string | null>(null);

  React.useEffect(() => {
    setInput(largeTransactionThreshold ?? "");
  }, [largeTransactionThreshold]);

  const save = () => {
    const value = input === "" ? null : Number(input);
    if (value !== null && !(Number.isFinite(value) && value > 0)) {
      setError(t("notification_large_transaction_threshold_invalid"));
      return;
    }
    if (value !== largeTransactionThreshold) {
      updateUserSettingsMutation.mutate(
        { largeTransactionThreshold: value },
        { onError: () => setInput(largeTransactionThreshold ?? "") },
      );
    }
  };

  return (
    <NumberInput
      w="100%"
      aria-label={t("notification_large_transaction_threshold")}
      placeholder={t("notification_large_transaction_threshold_placeholder")}
      prefix={getCurrencySymbol(preferredCurrency)}
      clampBehavior="none"
      decimalScale={decimalPlaces}
      allowNegative={false}
      value={input}
      error={error}
      onChange={(value) => {
        setInput(value);
        setError(null);
      }}
      onBlur={save}
    />
  );
};

export default LargeTransactionThresholdInput;
