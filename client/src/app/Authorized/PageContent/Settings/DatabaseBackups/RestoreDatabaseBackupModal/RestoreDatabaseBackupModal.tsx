import { Stack } from "@mantine/core";
import {
  Alert,
  BodyText,
  Button,
  Modal,
  TextInput,
} from "@teelur/budget-board-ui";
import { TriangleAlertIcon } from "lucide-react";
import { useField } from "@mantine/form";
import React from "react";
import { useTranslation } from "react-i18next";
import type { IDatabaseBackupRunResponse } from "~/models/databaseBackup";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";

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
  const { dayjs, dateFormat } = useLocale();
  const confirmationPhrase = useField<string>({ initialValue: "" });

  return (
    <Modal
      opened
      onClose={onClose}
      title={t("database_backup_restore_confirm_title")}
    >
      <Stack gap="0.25rem">
        <BodyText tone="primary" size="sm">
          {t("database_backup_restore_confirm_message", {
            createdAt: dayjs(backup.createdAt).format(`${dateFormat} LT`),
          })}
        </BodyText>
        <BodyText tone="secondary" size="sm">
          {t("database_backup_restore_confirm_warning")}
        </BodyText>
        {backup.isSchemaOlder && (
          <Alert
            color="warning"
            variant="light"
            icon={<TriangleAlertIcon size="1rem" />}
            title={t("database_backup_restore_older_schema_title")}
          >
            {t("database_backup_restore_older_schema_warning")}
          </Alert>
        )}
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
