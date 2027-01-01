import { Stack } from "@mantine/core";
import { Alert, BodyText, Divider, Skeleton } from "@teelur/budget-board-ui";
import { isAxiosError } from "axios";
import { TriangleAlertIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import RestoreDatabaseBackupModal from "./RestoreDatabaseBackupModal/RestoreDatabaseBackupModal";
import { useDatabaseBackupMutations } from "~/hooks/mutations/useDatabaseBackupMutations";
import { useDatabaseBackupsQuery } from "~/hooks/queries/useDatabaseBackupsQuery";
import type { IDatabaseBackupRunResponse } from "~/models/databaseBackup";
import DatabaseBackupSettings from "./DatabaseBackupSettings/DatabaseBackupSettings";
import DatabaseBackupHistory from "./DatabaseBackupHistory/DatabaseBackupHistory";
import AvailableDatabaseBackups from "./AvailableDatabaseBackups/AvailableDatabaseBackups";

const DatabaseBackups = (): React.ReactNode => {
  const { t } = useTranslation();
  const backupsQuery = useDatabaseBackupsQuery(true);
  const { deleteBackup, restoreBackup, updateSettings } =
    useDatabaseBackupMutations();
  const [backupToRestore, setBackupToRestore] =
    React.useState<IDatabaseBackupRunResponse | null>(null);

  if (backupsQuery.isPending) {
    return <Skeleton height={360} />;
  }

  if (backupsQuery.isError || !backupsQuery.data) {
    if (
      isAxiosError(backupsQuery.error) &&
      ["ECONNABORTED", "ETIMEDOUT"].includes(backupsQuery.error.code ?? "")
    ) {
      return (
        <Alert
          color="error"
          variant="light"
          icon={<TriangleAlertIcon size="1rem" />}
          title={t("database_backup_storage_unavailable")}
        >
          {t("database_backup_storage_check_timeout")}
        </Alert>
      );
    }

    if (
      backupsQuery.error &&
      typeof backupsQuery.error === "object" &&
      "response" in backupsQuery.error &&
      backupsQuery.error.response &&
      typeof backupsQuery.error.response === "object" &&
      "status" in backupsQuery.error.response &&
      backupsQuery.error.response.status === 403
    ) {
      return <BodyText>{t("database_backup_access_denied")}</BodyText>;
    }
    return <BodyText>{t("database_backup_load_error")}</BodyText>;
  }

  const data = backupsQuery.data;
  const isOperationPending = data.hasActiveOperation || data.maintenanceMode;
  const canRetryRestore =
    data.maintenanceMode &&
    data.runs.some((run) => run.status === "recovery_required");

  const confirmRestore = () => {
    if (!backupToRestore) {
      return;
    }
    restoreBackup.mutate(
      { backupId: backupToRestore.id, confirmationPhrase: "RESTORE" },
      { onSuccess: () => setBackupToRestore(null) },
    );
  };

  return (
    <Stack gap="0.5rem">
      <BodyText tone="secondary" size="sm">
        {t("database_backup_description")}
      </BodyText>
      {!data.storageAvailable && (
        <Alert
          color="error"
          variant="light"
          icon={<TriangleAlertIcon size="1rem" />}
          title={t("database_backup_storage_unavailable")}
        >
          {t(
            `database_backup_storage_error_${data.storageErrorCode ?? "storage_unavailable"}`,
            { defaultValue: t("database_backup_failure_storage") },
          )}
        </Alert>
      )}
      {data.maintenanceMode && (
        <Alert
          color="warning"
          variant="light"
          icon={<TriangleAlertIcon size="1rem" />}
          title={t("database_backup_recovery_required")}
        >
          {t("database_backup_recovery_description")}
        </Alert>
      )}
      <DatabaseBackupSettings
        data={data}
        isOperationPending={isOperationPending}
        isUpdateSettingsPending={updateSettings.isPending}
        saveSettings={updateSettings.mutate}
      />
      <Divider />
      <AvailableDatabaseBackups
        runs={data.runs}
        disabled={
          !data.storageAvailable || (isOperationPending && !canRetryRestore)
        }
        isRestorePending={restoreBackup.isPending}
        isDeleteDisabled={isOperationPending}
        isDeletePending={deleteBackup.isPending}
        onRestore={setBackupToRestore}
        onDelete={(backup) => deleteBackup.mutate(backup.id)}
      />
      <Divider />
      <DatabaseBackupHistory
        data={data}
        isOperationPending={isOperationPending}
      />
      {backupToRestore && (
        <RestoreDatabaseBackupModal
          backup={backupToRestore}
          isPending={restoreBackup.isPending}
          onClose={() => setBackupToRestore(null)}
          onConfirm={confirmRestore}
        />
      )}
    </Stack>
  );
};

export default DatabaseBackups;
