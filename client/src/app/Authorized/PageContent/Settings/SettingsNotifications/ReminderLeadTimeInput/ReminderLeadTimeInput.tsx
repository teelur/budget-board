import { NumberInput } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useUpdateUserSettingsMutation } from "~/hooks/mutations/userSettings/useUpdateUserSettingsMutation";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

const minDays = 1;
const maxDays = 365;

const ReminderLeadTimeInput = (): React.ReactNode => {
  const { t } = useTranslation();
  const { recurringReminderLeadTimeDays } = useUserSettings();
  const updateUserSettingsMutation = useUpdateUserSettingsMutation();
  const [input, setInput] = React.useState<number | string>(
    recurringReminderLeadTimeDays,
  );
  const [error, setError] = React.useState<string | null>(null);

  React.useEffect(() => {
    setInput(recurringReminderLeadTimeDays);
  }, [recurringReminderLeadTimeDays]);

  const save = () => {
    const value = Number(input);
    if (!Number.isInteger(value) || value < minDays || value > maxDays) {
      setError(t("notification_recurring_reminder_days_invalid"));
      return;
    }
    if (value !== recurringReminderLeadTimeDays) {
      updateUserSettingsMutation.mutate(
        { recurringReminderLeadTimeDays: value },
        { onError: () => setInput(recurringReminderLeadTimeDays) },
      );
    }
  };

  return (
    <NumberInput
      w={220}
      size="xs"
      aria-label={t("notification_recurring_reminder_days")}
      description={t("notification_recurring_reminder_days_hint")}
      inputWrapperOrder={["input", "description", "error"]}
      min={minDays}
      max={maxDays}
      clampBehavior="none"
      allowDecimal={false}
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

export default ReminderLeadTimeInput;
