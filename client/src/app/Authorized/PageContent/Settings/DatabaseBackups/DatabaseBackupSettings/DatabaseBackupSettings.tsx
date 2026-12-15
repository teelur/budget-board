import { Stack } from "@mantine/core";
import { BodyText, Card } from "@teelur/budget-board-ui";
import DatabaseBackupSettingsForm from "./DatabaseBackupSettingsForm/DatabaseBackupSettingsForm";
import { useTranslation } from "react-i18next";
import type {
  IDatabaseBackupsResponse,
  IDatabaseBackupSettingsRequest,
} from "~/models/databaseBackup";

interface DatabaseBackupSettingsProps {
  data: IDatabaseBackupsResponse;
  isOperationPending: boolean;
  isUpdateSettingsPending: boolean;
  saveSettings: (settings: IDatabaseBackupSettingsRequest) => void;
}

const DatabaseBackupSettings = ({
  data,
  isOperationPending,
  isUpdateSettingsPending,
  saveSettings,
}: DatabaseBackupSettingsProps) => {
  const { t } = useTranslation();

  return (
    <Stack gap="0.5rem">
      <Stack gap={0}>
        <BodyText tone="primary" size="md" fw={500}>
          {t("database_backup_schedule_title")}
        </BodyText>
        <BodyText tone="secondary" size="sm">
          {t("database_backup_settings_description")}
        </BodyText>
      </Stack>
      <Card>
        <DatabaseBackupSettingsForm
          settings={data.settings}
          disabled={!data.storageAvailable || isOperationPending}
          isSaving={isUpdateSettingsPending}
          onSave={saveSettings}
        />
        {data.settings.scheduleEnabled && data.settings.nextScheduledAt && (
          <BodyText tone="muted" size="sm">
            {t("database_backup_next_run", {
              nextRun: new Date(data.settings.nextScheduledAt).toLocaleString(),
            })}
          </BodyText>
        )}
      </Card>
    </Stack>
  );
};

export default DatabaseBackupSettings;
