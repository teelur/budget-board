import { useDisclosure } from "@mantine/hooks";
import { PlusIcon } from "lucide-react";
import { Stack } from "@mantine/core";
import {
  BodyText,
  Button,
  CategorySelect,
  Modal,
  SegmentedControl,
  TextInput,
} from "@teelur/budget-board-ui";
import { useField } from "@mantine/form";
import React from "react";
import { useTranslation } from "react-i18next";
import { useAssetTypes } from "~/providers/AssetTypeProvider/AssetTypeProvider";
import { useCreateAssetTypeMutation } from "~/hooks/mutations/assetTypes/useCreateAssetTypeMutation";
import { ModalActions } from "~/components/ModalActions/ModalActions";

const AddAssetType = (): React.ReactNode => {
  const [isChildType, setIsChildType] = React.useState(false);

  const { t } = useTranslation();
  const [opened, { open, close }] = useDisclosure(false);
  const { allAssetTypes } = useAssetTypes();
  const createAssetTypeMutation = useCreateAssetTypeMutation();

  const nameField = useField<string>({
    initialValue: "",
    validate: (value) =>
      value.trim().length === 0 ? t("name_is_required") : null,
  });

  const parentField = useField<string>({
    initialValue: "",
  });

  const parentTypes = allAssetTypes.filter((type) => type.parent === "");

  const handleClose = () => {
    nameField.reset();
    parentField.reset();
    setIsChildType(false);
    close();
  };

  const submit = () =>
    createAssetTypeMutation.mutate(
      {
        value: nameField.getValue(),
        parent: isChildType ? parentField.getValue() : "",
      },
      { onSuccess: handleClose },
    );

  return (
    <>
      <Button
        variant="filled"
        color="primary"
        size="compact-sm"
        leftSection={<PlusIcon size="1rem" />}
        onClick={open}
      >
        {t("add_asset_type")}
      </Button>
      <Modal opened={opened} onClose={handleClose} title={t("add_asset_type")}>
        <Stack gap="0.5rem">
          <TextInput
            {...nameField.getInputProps()}
            label={t("asset_type_name")}
          />
          <Stack gap="0.25rem" justify="center">
            <BodyText tone="primary" size="sm" fw={600}>
              {t("category_level")}
            </BodyText>
            <SegmentedControl
              color="secondary"
              size="sm"
              fullWidth
              value={isChildType ? "child" : "parent"}
              data={[
                { label: t("parent"), value: "parent" },
                { label: t("child"), value: "child" },
              ]}
              onChange={(val) => {
                const child = val === "child";
                setIsChildType(child);
                if (!child) {
                  parentField.reset();
                }
              }}
              aria-label={t("category_level")}
            />
          </Stack>
          {isChildType && (
            <CategorySelect
              w="100%"
              label={t("parent_asset_type")}
              categories={parentTypes}
              value={parentField.getValue()}
              onChange={(val: string) => parentField.setValue(val)}
              withinPortal
            />
          )}
          <ModalActions
            actionLabel={t("add_asset_type")}
            isPending={createAssetTypeMutation.isPending}
            onAction={submit}
            onCancel={handleClose}
          />
        </Stack>
      </Modal>
    </>
  );
};

export default AddAssetType;
