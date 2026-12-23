import { Stack } from "@mantine/core";
import { NumberInput } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useUpdateUserSettingsMutation } from "~/hooks/mutations/userSettings/useUpdateUserSettingsMutation";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

const NotificationThresholdSettings = (): React.ReactNode => {
  const { t } = useTranslation();
  const {
    largeTransactionThreshold,
    recurringReminderLeadTimeDays,
    decimalPlaces,
  } = useUserSettings();
  const updateUserSettingsMutation = useUpdateUserSettingsMutation();
  const [largeThresholdInput, setLargeThresholdInput] = React.useState<
    number | string
  >(largeTransactionThreshold ?? "");
  const [reminderLeadTimeInput, setReminderLeadTimeInput] = React.useState<
    number | string
  >(recurringReminderLeadTimeDays);

  React.useEffect(() => {
    setLargeThresholdInput(largeTransactionThreshold ?? "");
  }, [largeTransactionThreshold]);

  React.useEffect(() => {
    setReminderLeadTimeInput(recurringReminderLeadTimeDays);
  }, [recurringReminderLeadTimeDays]);

  return (
    <Stack gap="xs">
      <NumberInput
        label={t("notification_large_transaction_threshold")}
        description={t("notification_large_transaction_threshold_description")}
        placeholder={t("notification_threshold_disabled")}
        min={0.01}
        decimalScale={decimalPlaces}
        allowNegative={false}
        value={largeThresholdInput}
        onChange={setLargeThresholdInput}
        onBlur={() => {
          const value =
            typeof largeThresholdInput === "number"
              ? largeThresholdInput
              : largeThresholdInput.trim() === ""
                ? null
                : Number(largeThresholdInput);
          if (value === null || (Number.isFinite(value) && value > 0)) {
            if (value !== largeTransactionThreshold) {
              updateUserSettingsMutation.mutate({
                largeTransactionThreshold: value,
              });
            }
          }
        }}
      />
      <NumberInput
        label={t("notification_recurring_reminder_days")}
        description={t("notification_recurring_reminder_days_description")}
        min={1}
        max={365}
        step={1}
        allowDecimal={false}
        allowNegative={false}
        value={reminderLeadTimeInput}
        onChange={setReminderLeadTimeInput}
        onBlur={() => {
          const value =
            typeof reminderLeadTimeInput === "number"
              ? reminderLeadTimeInput
              : Number(reminderLeadTimeInput);
          if (
            Number.isInteger(value) &&
            value >= 1 &&
            value <= 365 &&
            value !== recurringReminderLeadTimeDays
          ) {
            updateUserSettingsMutation.mutate({
              recurringReminderLeadTimeDays: value,
            });
          }
        }}
      />
    </Stack>
  );
};

export default NotificationThresholdSettings;
