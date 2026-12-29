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
      w={220}
      size="xs"
      aria-label={t("notification_large_transaction_threshold")}
      description={
        input === ""
          ? t("notification_large_transaction_threshold_unset")
          : t("notification_large_transaction_threshold_set")
      }
      inputWrapperOrder={["input", "description", "error"]}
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
