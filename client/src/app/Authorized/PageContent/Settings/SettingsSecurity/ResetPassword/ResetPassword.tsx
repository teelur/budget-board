import { useDisclosure } from "@mantine/hooks";
import { hasLength, useField } from "@mantine/form";
import { Stack } from "@mantine/core";
import { Button, Modal, PasswordInput } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useUpdatePasswordMutation } from "~/hooks/mutations/auth/useUpdatePasswordMutation";
import { ModalActions } from "~/components/ModalActions/ModalActions";
import SettingRow from "~/components/SettingRow/SettingRow";

const ResetPassword = (): React.ReactNode => {
  const { t } = useTranslation();
  const updatePasswordMutation = useUpdatePasswordMutation();
  const [opened, { open, close }] = useDisclosure(false);

  const oldPasswordField = useField<string>({
    initialValue: "",
    validate: hasLength(
      { min: 3 },
      t("password_min_length_message", { minLength: 3 }),
    ),
  });
  const newPasswordField = useField<string>({
    initialValue: "",
    validate: hasLength(
      { min: 3 },
      t("password_min_length_message", { minLength: 3 }),
    ),
  });
  const confirmNewPasswordField = useField<string>({
    initialValue: "",
    validate: (value: string) =>
      value !== newPasswordField.getValue()
        ? t("passwords_do_not_match")
        : null,
  });

  const handleClose = () => {
    oldPasswordField.reset();
    newPasswordField.reset();
    confirmNewPasswordField.reset();
    close();
  };

  const submit = async () => {
    const errors = await Promise.all([
      oldPasswordField.validate(),
      newPasswordField.validate(),
      confirmNewPasswordField.validate(),
    ]);
    if (errors.some(Boolean)) {
      return;
    }
    updatePasswordMutation.mutate(
      {
        oldPassword: oldPasswordField.getValue(),
        newPassword: newPasswordField.getValue(),
      },
      { onSuccess: handleClose },
    );
  };

  return (
    <>
      <SettingRow
        title={t("password")}
        description={t("reset_password_description")}
      >
        <Button
          variant="filled"
          color="primary"
          size="compact-sm"
          w="100%"
          onClick={open}
        >
          {t("change_password")}
        </Button>
      </SettingRow>
      <Modal opened={opened} onClose={handleClose} title={t("change_password")}>
        <Stack gap="0.75rem">
          <PasswordInput
            {...oldPasswordField.getInputProps()}
            label={t("current_password")}
          />
          <PasswordInput
            {...newPasswordField.getInputProps()}
            label={t("new_password")}
          />
          <PasswordInput
            {...confirmNewPasswordField.getInputProps()}
            label={t("confirm_new_password")}
          />
          <ModalActions
            actionLabel={t("save")}
            isPending={updatePasswordMutation.isPending}
            onAction={submit}
            onCancel={handleClose}
          />
        </Stack>
      </Modal>
    </>
  );
};

export default ResetPassword;
