import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { AxiosError } from "axios";
import {
  databaseBackupsQueryKey,
  translateAxiosError,
} from "~/helpers/requests";
import { NotificationType, showNotification } from "~/helpers/notifications";
import type {
  IDatabaseBackupOperationResponse,
  IDatabaseBackupSettingsRequest,
} from "~/models/databaseBackup";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";
import { useTranslation } from "react-i18next";

const backupErrorMessageKeys: Record<string, string> = {
  backup_integrity_failed: "database_backup_error_integrity",
  backup_schema_newer: "database_backup_error_schema_newer",
  backup_schema_unknown: "database_backup_error_schema_unknown",
  backup_unavailable: "database_backup_error_unavailable",
  catalog_unavailable: "database_backup_failure_storage",
  invalid_day_of_week: "database_backup_error_invalid_day",
  invalid_frequency: "database_backup_error_invalid_frequency",
  invalid_retention_count: "database_backup_retention_invalid",
  invalid_scheduled_time: "database_backup_time_invalid",
  operation_failed: "database_backup_failure_generic",
  operation_in_progress: "database_backup_error_in_progress",
  restore_confirmation_required: "database_backup_error_confirmation",
  restore_failed_recovered: "database_backup_failure_restore_recovered",
  restore_recovery_required: "database_backup_failure_recovery_required",
  restore_session_invalidation_required:
    "database_backup_failure_session_invalidation_pending",
  safety_backup_failed: "database_backup_failure_safety",
  safety_backup_unavailable: "database_backup_failure_recovery_required",
  storage_permission_denied: "database_backup_failure_permissions",
  storage_unavailable: "database_backup_failure_storage",
};

const getBackupErrorMessageKey = (error: AxiosError): string | undefined => {
  const responseData: unknown = error.response?.data;
  if (
    !responseData ||
    typeof responseData !== "object" ||
    !("detail" in responseData) ||
    typeof responseData.detail !== "string"
  ) {
    return undefined;
  }

  return backupErrorMessageKeys[responseData.detail];
};

export const useDatabaseBackupMutations = () => {
  const { request } = useAuth();
  const queryClient = useQueryClient();
  const { t } = useTranslation();

  const invalidateBackups = async () => {
    await queryClient.invalidateQueries({
      queryKey: [databaseBackupsQueryKey],
    });
  };
  const notifyError = (error: AxiosError) => {
    const messageKey = getBackupErrorMessageKey(error);
    showNotification({
      type: NotificationType.Error,
      message: messageKey ? t(messageKey) : translateAxiosError(error),
    });
  };

  const updateSettings = useMutation({
    mutationFn: async (data: IDatabaseBackupSettingsRequest) =>
      await request({
        url: "/api/admin/database-backups/settings",
        method: "PUT",
        data,
      }),
    onSuccess: async () => {
      await invalidateBackups();
      showNotification({
        type: NotificationType.Success,
        message: t("database_backup_settings_saved"),
      });
    },
    onError: notifyError,
  });

  const createBackup = useMutation({
    mutationFn: async (): Promise<IDatabaseBackupOperationResponse> => {
      const response = await request({
        url: "/api/admin/database-backups",
        method: "POST",
      });
      return response.data as IDatabaseBackupOperationResponse;
    },
    onSuccess: async () => {
      await invalidateBackups();
      showNotification({
        type: NotificationType.Information,
        message: t("database_backup_started"),
      });
    },
    onError: notifyError,
  });

  const restoreBackup = useMutation({
    mutationFn: async ({
      backupId,
      confirmationPhrase,
    }: {
      backupId: string;
      confirmationPhrase: string;
    }): Promise<IDatabaseBackupOperationResponse> => {
      const response = await request({
        url: `/api/admin/database-backups/${backupId}/restore`,
        method: "POST",
        data: { confirmationPhrase },
      });
      return response.data as IDatabaseBackupOperationResponse;
    },
    onSuccess: async () => {
      await invalidateBackups();
      showNotification({
        type: NotificationType.Information,
        message: t("database_backup_restore_started"),
      });
    },
    onError: notifyError,
  });

  const deleteBackup = useMutation({
    mutationFn: async (backupId: string) =>
      await request({
        url: `/api/admin/database-backups/${backupId}`,
        method: "DELETE",
      }),
    onSuccess: async () => {
      await invalidateBackups();
      showNotification({
        type: NotificationType.Success,
        message: t("database_backup_deleted"),
      });
    },
    onError: notifyError,
  });

  return { updateSettings, createBackup, restoreBackup, deleteBackup };
};
