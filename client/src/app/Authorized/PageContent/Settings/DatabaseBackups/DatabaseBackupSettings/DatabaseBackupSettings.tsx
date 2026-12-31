import { Stack } from "@mantine/core";
import { useDisclosure } from "@mantine/hooks";
import { BodyText, Button, Modal } from "@teelur/budget-board-ui";
import DatabaseBackupSettingsForm from "./DatabaseBackupSettingsForm/DatabaseBackupSettingsForm";
import { useTranslation } from "react-i18next";
import type {
  IDatabaseBackupsResponse,
  IDatabaseBackupSettingsRequest,
} from "~/models/databaseBackup";
import SettingRow from "~/components/SettingRow/SettingRow";

interface DatabaseBackupSettingsProps {
  data: IDatabaseBackupsResponse;
  isOperationPending: boolean;
  isUpdateSettingsPending: boolean;
  saveSettings: (
    settings: IDatabaseBackupSettingsRequest,
    options?: { onSuccess?: () => void },
  ) => void;
}

const DatabaseBackupSettings = ({
  data,
  isOperationPending,
  isUpdateSettingsPending,
  saveSettings,
}: DatabaseBackupSettingsProps) => {
  const { t } = useTranslation();
  const [opened, { open, close }] = useDisclosure(false);
  const { settings } = data;
  const disabled = !data.storageAvailable || isOperationPending;

  const getSummary = (): string => {
    if (!settings.scheduleEnabled) {
      return t("database_backup_summary_off");
    }
    const values = {
      time: settings.scheduledTime,
      retention: settings.retentionCount,
    };
    return settings.frequency === "weekly"
      ? t("database_backup_summary_weekly", {
          ...values,
          day: t(`day_${(settings.dayOfWeek ?? "Monday").toLowerCase()}`),
        })
      : t("database_backup_summary_daily", values);
  };

  return (
    <>
      <SettingRow
        title={t("database_backup_schedule_title")}
        description={getSummary()}
        status={
          settings.scheduleEnabled &&
          settings.nextScheduledAt && (
            <BodyText tone="muted" size="sm">
              {t("database_backup_next_run", {
                nextRun: new Date(settings.nextScheduledAt).toLocaleString(),
              })}
            </BodyText>
          )
        }
      >
        <Button
          variant="filled"
          color="primary"
          size="compact-sm"
          w="100%"
          disabled={disabled}
          onClick={open}
        >
          {t("edit")}
        </Button>
      </SettingRow>
      <Modal
        opened={opened}
        onClose={close}
        title={t("database_backup_schedule_title")}
      >
        <Stack gap="0.75rem">
          <BodyText tone="secondary" size="sm">
            {t("database_backup_settings_description")}
          </BodyText>
          <DatabaseBackupSettingsForm
            settings={settings}
            disabled={disabled}
            isSaving={isUpdateSettingsPending}
            onCancel={close}
            onSave={(request) => saveSettings(request, { onSuccess: close })}
          />
        </Stack>
      </Modal>
    </>
  );
};

export default DatabaseBackupSettings;
