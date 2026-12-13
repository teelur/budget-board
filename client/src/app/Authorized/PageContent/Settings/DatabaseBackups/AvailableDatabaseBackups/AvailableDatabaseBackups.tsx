import { Group, Stack } from "@mantine/core";
import { BodyText, Button, Card } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import type { IDatabaseBackupRunResponse } from "~/models/databaseBackup";
import { formatBytes } from "../DatabaseBackupHistory/DatabaseBackupRuns/DatabaseBackupRuns";

interface AvailableDatabaseBackupsProps {
  runs: IDatabaseBackupRunResponse[];
  disabled: boolean;
  isRestorePending: boolean;
  onRestore: (run: IDatabaseBackupRunResponse) => void;
}

const AvailableDatabaseBackups = ({
  runs,
  disabled,
  isRestorePending,
  onRestore,
}: AvailableDatabaseBackupsProps): React.ReactNode => {
  const { t } = useTranslation();
  const availableBackups = runs.filter((run) => run.canRestore);

  return (
    <Stack gap="0.5rem">
      <Stack gap={0}>
        <BodyText tone="primary" size="md" fw={500}>
          {t("database_backup_available_title")}
        </BodyText>
        <BodyText tone="secondary" size="sm">
          {t("database_backup_available_description")}
        </BodyText>
      </Stack>
      {availableBackups.length === 0 ? (
        <BodyText tone="muted" size="sm" ta="center">
          {t("database_backup_no_available")}
        </BodyText>
      ) : (
        <Stack gap="0.5rem">
          {availableBackups.map((backup) => (
            <Card key={backup.id}>
              <Group justify="space-between" align="center" wrap="nowrap">
                <Stack gap="0.125rem">
                  <BodyText>
                    {t(`database_backup_trigger_${backup.trigger}`)}
                  </BodyText>
                  <BodyText tone="secondary" size="sm">
                    {new Date(backup.createdAt).toLocaleString()}
                  </BodyText>
                  {backup.sizeBytes !== null && (
                    <BodyText tone="muted" size="sm">
                      {t("database_backup_size", {
                        size: formatBytes(backup.sizeBytes),
                      })}
                    </BodyText>
                  )}
                </Stack>
                <Button
                  variant="outline"
                  color="primary"
                  size="compact-sm"
                  disabled={disabled || isRestorePending}
                  onClick={() => onRestore(backup)}
                >
                  {t("database_backup_restore")}
                </Button>
              </Group>
            </Card>
          ))}
        </Stack>
      )}
    </Stack>
  );
};

export default AvailableDatabaseBackups;
