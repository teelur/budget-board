import { Group, Stack } from "@mantine/core";
import { BodyText, Button, HeadingText } from "@teelur/budget-board-ui";
import { DatabaseBackupIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import DatabaseBackupRuns, {
  formatBytes,
} from "./DatabaseBackupRuns/DatabaseBackupRuns";
import { IDatabaseBackupsResponse } from "~/models/databaseBackup";
import { useDatabaseBackupMutations } from "~/hooks/mutations/useDatabaseBackupMutations";

interface IDatabaseBackupHistoryProps {
  data: IDatabaseBackupsResponse;
  isOperationPending: boolean;
}

const DatabaseBackupHistory = ({
  data,
  isOperationPending,
}: IDatabaseBackupHistoryProps) => {
  const { t } = useTranslation();
  const { createBackup } = useDatabaseBackupMutations();

  return (
    <Stack gap="0.5rem">
      <Stack gap={0}>
        <Group justify="space-between" align="center">
          <HeadingText tone="heading" level={5}>
            {t("database_backup_history_title")}
          </HeadingText>
          <Button
            variant="filled"
            color="primary"
            size="compact-sm"
            leftSection={<DatabaseBackupIcon size="1rem" />}
            disabled={!data.storageAvailable || isOperationPending}
            loading={createBackup.isPending}
            onClick={() => createBackup.mutate()}
          >
            {t("database_backup_create")}
          </Button>
        </Group>
        {data.freeSpaceBytes !== null && (
          <BodyText tone="secondary" size="sm">
            {t("database_backup_free_space", {
              size: formatBytes(data.freeSpaceBytes),
            })}
          </BodyText>
        )}
      </Stack>
      <DatabaseBackupRuns runs={data.runs} />
    </Stack>
  );
};

export default DatabaseBackupHistory;
