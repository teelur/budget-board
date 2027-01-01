import { useDisclosure } from "@mantine/hooks";
import { Stack } from "@mantine/core";
import { BodyText, Button, Modal, TextInput } from "@teelur/budget-board-ui";
import React from "react";
import { isNotEmpty, useField } from "@mantine/form";
import { useTranslation } from "react-i18next";
import { useUpdateAccessTokenMutation } from "~/hooks/mutations/simpleFin/useUpdateAccessTokenMutation";
import { ModalActions } from "~/components/ModalActions/ModalActions";

const LinkSimpleFin = (): React.ReactNode => {
  const { t } = useTranslation();
  const updateAccessTokenMutation = useUpdateAccessTokenMutation();

  const [opened, { open, close }] = useDisclosure(false);

  const simpleFinKeyField = useField<string>({
    initialValue: "",
    validate: isNotEmpty(t("simplefin_key_is_required")),
  });

  const handleClose = () => {
    simpleFinKeyField.reset();
    close();
  };

  const submit = async () => {
    if (await simpleFinKeyField.validate()) {
      return;
    }
    updateAccessTokenMutation.mutate(simpleFinKeyField.getValue(), {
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
      <Modal opened={opened} onClose={handleClose} title={t("simplefin")}>
        <Stack gap="0.75rem">
          <BodyText tone="secondary" size="sm">
            {t("link_simplefin_description")}
          </BodyText>
          <TextInput
            {...simpleFinKeyField.getInputProps()}
            label={t("simplefin_access_token")}
          />
          <ModalActions
            actionLabel={t("set_access_token")}
            isPending={updateAccessTokenMutation.isPending}
            onAction={submit}
            onCancel={handleClose}
          />
        </Stack>
      </Modal>
    </>
  );
};

export default LinkSimpleFin;
