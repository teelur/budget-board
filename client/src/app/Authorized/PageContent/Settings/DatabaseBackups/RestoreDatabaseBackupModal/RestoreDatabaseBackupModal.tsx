import { Stack } from "@mantine/core";
import { Button, Modal, TextInput } from "@teelur/budget-board-ui";
import { useField } from "@mantine/form";
import React from "react";
import { useTranslation } from "react-i18next";
import type { IDatabaseBackupRunResponse } from "~/models/databaseBackup";

interface RestoreDatabaseBackupModalProps {
  backup: IDatabaseBackupRunResponse;
  isPending: boolean;
  onClose: () => void;
  onConfirm: () => void;
}

const RestoreDatabaseBackupModal = ({
  backup,
  isPending,
  onClose,
  onConfirm,
}: RestoreDatabaseBackupModalProps): React.ReactNode => {
  const { t } = useTranslation();
  const confirmationPhrase = useField<string>({ initialValue: "" });

  return (
    <Modal
      opened
      onClose={onClose}
      title={t("database_backup_restore_confirm_title")}
    >
      <Stack gap="sm">
        <div>
          {t("database_backup_restore_confirm_message", {
            createdAt: new Date(backup.createdAt).toLocaleString(),
          })}
        </div>
        <div>{t("database_backup_restore_confirm_warning")}</div>
        <TextInput
          label={t("database_backup_restore_confirmation")}
          description={t("database_backup_restore_confirmation_description")}
          autoComplete="off"
          {...confirmationPhrase.getInputProps()}
        />
        <Button
          variant="filled"
          color="error"
          size="compact-sm"
          loading={isPending}
          disabled={confirmationPhrase.getValue() !== "RESTORE"}
          onClick={onConfirm}
        >
          {t("database_backup_restore_confirm_button")}
        </Button>
      </Stack>
    </Modal>
  );
};

export default RestoreDatabaseBackupModal;
