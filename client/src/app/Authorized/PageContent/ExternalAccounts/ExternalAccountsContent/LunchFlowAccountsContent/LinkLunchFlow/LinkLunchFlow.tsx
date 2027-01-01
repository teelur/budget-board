import { useDisclosure } from "@mantine/hooks";
import { Stack } from "@mantine/core";
import { BodyText, Button, Modal, TextInput } from "@teelur/budget-board-ui";
import React from "react";
import { isNotEmpty, useField } from "@mantine/form";
import { useTranslation } from "react-i18next";
import { useUpdateApiKeyMutation } from "~/hooks/mutations/lunchFlow/useUpdateApiKeyMutation";
import { ModalActions } from "~/components/ModalActions/ModalActions";

const LinkLunchFlow = (): React.ReactNode => {
  const { t } = useTranslation();
  const updateApiKeyMutation = useUpdateApiKeyMutation();

  const [opened, { open, close }] = useDisclosure(false);

  const lunchFlowKeyField = useField<string>({
    initialValue: "",
    validate: isNotEmpty(t("lunchflow_key_is_required")),
  });

  const handleClose = () => {
    lunchFlowKeyField.reset();
    close();
  };

  const submit = async () => {
    if (await lunchFlowKeyField.validate()) {
      return;
    }
    updateApiKeyMutation.mutate(lunchFlowKeyField.getValue(), {
      onSuccess: handleClose,
    });
  };

  return (
    <>
      <Button
        variant="filled"
        color="primary"
        size="compact-sm"
        w="100%"
        onClick={open}
      >
        {t("connect")}
      </Button>
      <Modal opened={opened} onClose={handleClose} title={t("lunchflow")}>
        <Stack gap="0.75rem">
          <BodyText tone="secondary" size="sm">
            {t("link_lunchflow_description")}
          </BodyText>
          <TextInput
            {...lunchFlowKeyField.getInputProps()}
            label={t("lunchflow_api_key")}
          />
          <ModalActions
            actionLabel={t("set_api_key")}
            isPending={updateApiKeyMutation.isPending}
            onAction={submit}
            onCancel={handleClose}
          />
        </Stack>
      </Modal>
    </>
  );
};

export default LinkLunchFlow;
