import { Group, Stack } from "@mantine/core";
import {
  Checkbox,
  NumberInput,
  Select,
  TextInput,
} from "@teelur/budget-board-ui";
import { useField } from "@mantine/form";
import React from "react";
import { useTranslation } from "react-i18next";
import type {
  DatabaseBackupFrequency,
  IDatabaseBackupSettingsRequest,
  IDatabaseBackupSettingsResponse,
} from "~/models/databaseBackup";
import { ModalActions } from "~/components/ModalActions/ModalActions";

interface DatabaseBackupSettingsFormProps {
  settings: IDatabaseBackupSettingsResponse;
  disabled: boolean;
  isSaving: boolean;
  onCancel: () => void;
  onSave: (settings: IDatabaseBackupSettingsRequest) => void;
}

const daysOfWeek = [
  "Monday",
  "Tuesday",
  "Wednesday",
  "Thursday",
  "Friday",
  "Saturday",
  "Sunday",
];

const DatabaseBackupSettingsForm = ({
  settings,
  disabled,
  isSaving,
  onCancel,
  onSave,
}: DatabaseBackupSettingsFormProps): React.ReactNode => {
  const { t } = useTranslation();
  const scheduleEnabled = useField<boolean>({
    initialValue: settings.scheduleEnabled,
  });
  const frequency = useField<DatabaseBackupFrequency>({
    initialValue: settings.frequency,
  });
  const dayOfWeek = useField<string>({
    initialValue: settings.dayOfWeek ?? "Monday",
  });
  const scheduledTime = useField<string>({
    initialValue: settings.scheduledTime,
    validate: (value) =>
      /^([01]\d|2[0-3]):[0-5]\d$/.test(value)
        ? null
        : t("database_backup_time_invalid"),
  });
  const retentionCount = useField<number | string>({
    initialValue: settings.retentionCount,
    validate: (value) =>
      Number.isInteger(Number(value)) && Number(value) >= 1
        ? null
        : t("database_backup_retention_invalid"),
  });

  React.useEffect(() => {
    scheduleEnabled.setValue(settings.scheduleEnabled);
    frequency.setValue(settings.frequency);
    dayOfWeek.setValue(settings.dayOfWeek ?? "Monday");
    scheduledTime.setValue(settings.scheduledTime);
    retentionCount.setValue(settings.retentionCount);
  }, [settings]);

  const save = async () => {
    if ((await scheduledTime.validate()) || (await retentionCount.validate())) {
      return;
    }

    onSave({
      scheduleEnabled: scheduleEnabled.getValue(),
      frequency: frequency.getValue(),
      dayOfWeek:
        frequency.getValue() === "weekly" ? dayOfWeek.getValue() : null,
      scheduledTime: scheduledTime.getValue(),
      retentionCount: Number(retentionCount.getValue()),
    });
  };

  return (
    <Stack gap="xs">
      <Checkbox
        label={t("database_backup_schedule_enabled")}
        checked={scheduleEnabled.getValue()}
        disabled={disabled}
        onChange={(event) =>
          scheduleEnabled.setValue(event.currentTarget.checked)
        }
      />
      <Group grow align="flex-start">
        <Select
          label={t("database_backup_frequency")}
          data={[
            { value: "daily", label: t("database_backup_daily") },
            { value: "weekly", label: t("database_backup_weekly") },
          ]}
          disabled={disabled}
          {...frequency.getInputProps()}
        />
        {frequency.getValue() === "weekly" && (
          <Select
            label={t("database_backup_day_of_week")}
            data={daysOfWeek.map((day) => ({
              value: day,
              label: t(`day_${day.toLowerCase()}`),
            }))}
            disabled={disabled}
            {...dayOfWeek.getInputProps()}
          />
        )}
      </Group>
      <Group grow align="flex-start">
        <TextInput
          type="time"
          label={t("database_backup_run_time")}
          disabled={disabled}
          {...scheduledTime.getInputProps()}
        />
        <NumberInput
          label={t("database_backup_retention_count")}
          min={1}
          allowDecimal={false}
          allowNegative={false}
          disabled={disabled}
          {...retentionCount.getInputProps()}
        />
      </Group>
      <ModalActions
        actionLabel={t("save")}
        actionDisabled={disabled}
        isPending={isSaving}
        onAction={save}
        onCancel={onCancel}
      />
    </Stack>
  );
};

export default DatabaseBackupSettingsForm;
