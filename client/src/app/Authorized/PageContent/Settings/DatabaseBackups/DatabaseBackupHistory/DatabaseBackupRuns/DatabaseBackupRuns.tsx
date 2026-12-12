import { Group, Stack } from "@mantine/core";
import { Badge, BodyText, Button, Card } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import type { IDatabaseBackupRunResponse } from "~/models/databaseBackup";

interface DatabaseBackupRunsProps {
  runs: IDatabaseBackupRunResponse[];
  disabled: boolean;
  isRestorePending: boolean;
  onRestore: (run: IDatabaseBackupRunResponse) => void;
}

const failureMessageKeys: Record<string, string> = {
  backup_archive_invalid: "database_backup_failure_archive_invalid",
  database_tool_unavailable: "database_backup_failure_tool_unavailable",
  operation_interrupted: "database_backup_failure_interrupted",
  restore_failed_recovered: "database_backup_failure_restore_recovered",
  restore_interrupted_recovered: "database_backup_failure_restore_recovered",
  restore_recovery_required: "database_backup_failure_recovery_required",
  retention_cleanup_failed: "database_backup_failure_retention",
  safety_backup_failed: "database_backup_failure_safety",
  safety_backup_unavailable: "database_backup_failure_recovery_required",
  storage_permission_denied: "database_backup_failure_permissions",
  storage_unavailable: "database_backup_failure_storage",
};

export const formatBytes = (size: number): string => {
  if (size < 1024) {
    return `${size} B`;
  }
  const units = ["KB", "MB", "GB", "TB"];
  let value = size / 1024;
  let unitIndex = 0;
  while (value >= 1024 && unitIndex < units.length - 1) {
    value /= 1024;
    unitIndex += 1;
  }
  return `${value.toFixed(1)} ${units[unitIndex]}`;
};

const formatElapsedSeconds = (startedAt: string, completedAt: string): string =>
  new Intl.NumberFormat(undefined, { maximumFractionDigits: 1 }).format(
    Math.max(0, Date.parse(completedAt) - Date.parse(startedAt)) / 1000,
  );

const DatabaseBackupRuns = ({
  runs,
  disabled,
  isRestorePending,
  onRestore,
}: DatabaseBackupRunsProps): React.ReactNode => {
  const { t } = useTranslation();

  if (runs.length === 0) {
    return (
      <BodyText tone="muted" size="sm" ta="center">
        {t("database_backup_no_runs")}
      </BodyText>
    );
  }

  return (
    <Stack gap="0.5rem">
      {runs.map((run) => (
        <Card key={run.id}>
          <Group justify="space-between" align="flex-start" wrap="nowrap">
            <Stack gap="0.125rem">
              <Group gap="0.5rem">
                <BodyText>
                  {t(`database_backup_operation_${run.operation}`)}
                </BodyText>
                <Badge
                  color={
                    run.status === "completed" ||
                    run.status === "completed_with_retention_warning"
                      ? "success"
                      : run.status === "failed" ||
                          run.status === "recovery_required"
                        ? "error"
                        : "muted"
                  }
                  size="xs"
                >
                  {t(`database_backup_status_${run.status}`)}
                </Badge>
              </Group>
              <BodyText tone="secondary" size="sm">
                {t("database_backup_run_details", {
                  trigger: t(`database_backup_trigger_${run.trigger}`),
                  createdAt: new Date(run.createdAt).toLocaleString(),
                })}
              </BodyText>
              <BodyText tone="muted" size="sm">
                {t("database_backup_id", { id: run.id.slice(0, 8) })}
              </BodyText>
              {run.startedAt && (
                <BodyText tone="muted" size="sm">
                  {t("database_backup_started_at", {
                    startedAt: new Date(run.startedAt).toLocaleString(),
                  })}
                </BodyText>
              )}
              {run.completedAt && (
                <BodyText tone="muted" size="sm">
                  {t("database_backup_completed_at", {
                    completedAt: new Date(run.completedAt).toLocaleString(),
                  })}
                </BodyText>
              )}
              {run.startedAt && run.completedAt && (
                <BodyText tone="muted" size="sm">
                  {t("database_backup_elapsed_seconds", {
                    seconds: formatElapsedSeconds(
                      run.startedAt,
                      run.completedAt,
                    ),
                  })}
                </BodyText>
              )}
              {run.sizeBytes !== null && (
                <BodyText tone="muted" size="sm">
                  {t("database_backup_size", {
                    size: formatBytes(run.sizeBytes),
                  })}
                </BodyText>
              )}
              {run.operation === "backup" &&
                (run.status === "completed" ||
                  run.status === "completed_with_retention_warning") &&
                !run.canRestore && (
                  <BodyText tone="muted" size="sm">
                    {t("database_backup_artifact_unavailable")}
                  </BodyText>
                )}
              {run.failureCode && (
                <BodyText tone="muted" size="sm">
                  {t(
                    failureMessageKeys[run.failureCode] ??
                      "database_backup_failure_generic",
                  )}
                </BodyText>
              )}
            </Stack>
            {run.canRestore && (
              <Button
                variant="outline"
                color="primary"
                size="compact-sm"
                disabled={disabled || isRestorePending}
                onClick={() => onRestore(run)}
              >
                {t("database_backup_restore")}
              </Button>
            )}
          </Group>
        </Card>
      ))}
    </Stack>
  );
};

export default DatabaseBackupRuns;
