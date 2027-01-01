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
import { CategoryTypes, ICategoryCreateRequest } from "~/models/category";
import React from "react";
import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";
import { useTranslation } from "react-i18next";
import { useCreateTransactionCategoryMutation } from "~/hooks/mutations/transactionCategories/useCreateTransactionCategoryMutation";
import { ModalActions } from "~/components/ModalActions/ModalActions";

const AddCategory = (): React.ReactNode => {
  const [isChildCategory, setIsChildCategory] = React.useState(false);

  const { t } = useTranslation();
  const [opened, { open, close }] = useDisclosure(false);
  const { allTransactionCategories } = useTransactionCategories();
  const createTransactionCategoryMutation =
    useCreateTransactionCategoryMutation();

  const nameField = useField<string>({
    initialValue: "",
    validate: (value) => (value.length === 0 ? t("name_is_required") : null),
  });
  const parentField = useField<string>({
    initialValue: "",
  });
  const categoryTypeField = useField<string>({
    initialValue: CategoryTypes.Expense,
  });

  const parentCategories = allTransactionCategories.filter(
    (category) => category.parent?.length === 0,
  );

  const getCategoryTypeForSubmit = (): string => {
    if (isChildCategory) {
      const parent = allTransactionCategories.find(
        (c) => c.value.toLowerCase() === parentField.getValue().toLowerCase(),
      );
      return parent?.categoryType ?? categoryTypeField.getValue();
    }
    return categoryTypeField.getValue();
  };

  const handleClose = () => {
    nameField.reset();
    parentField.reset();
    categoryTypeField.setValue(CategoryTypes.Expense);
    setIsChildCategory(false);
    close();
  };

  const submit = () =>
    createTransactionCategoryMutation.mutate(
      {
        value: nameField.getValue(),
        parent: parentField.getValue(),
        categoryType: getCategoryTypeForSubmit(),
      } as ICategoryCreateRequest,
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
        {t("add_category")}
      </Button>
      <Modal opened={opened} onClose={handleClose} title={t("add_category")}>
        <Stack gap="0.5rem">
          <TextInput
            {...nameField.getInputProps()}
            label={t("category_name")}
          />
          <Stack gap="0.25rem" justify="center">
            <BodyText tone="primary" size="sm" fw={600}>
              {t("category_level")}
            </BodyText>
            <SegmentedControl
              color="secondary"
              size="sm"
              fullWidth
              value={isChildCategory ? "child" : "parent"}
              data={[
                { label: t("parent"), value: "parent" },
                { label: t("child"), value: "child" },
              ]}
              onChange={(val) => {
                const child = val === "child";
                setIsChildCategory(child);
                if (!child) {
                  parentField.reset();
                }
              }}
              aria-label={t("category_level")}
            />
          </Stack>
          {isChildCategory ? (
            <CategorySelect
              w="100%"
              label={t("parent_category")}
              categories={parentCategories}
              value={parentField.getValue()}
              onChange={(val: string) => parentField.setValue(val)}
              withinPortal
            />
          ) : (
            <Stack gap="0.25rem">
              <BodyText tone="primary" size="sm" fw={600}>
                {t("category_type")}
              </BodyText>
              <SegmentedControl
                color="secondary"
                size="sm"
                fullWidth
                value={categoryTypeField.getValue()}
                data={[
                  { label: t("expense"), value: CategoryTypes.Expense },
                  { label: t("income"), value: CategoryTypes.Income },
                ]}
                onChange={(val) => categoryTypeField.setValue(val)}
                aria-label={t("category_type")}
              />
            </Stack>
          )}
          <ModalActions
            actionLabel={t("add_category")}
            isPending={createTransactionCategoryMutation.isPending}
            onAction={submit}
            onCancel={handleClose}
          />
        </Stack>
      </Modal>
    </>
  );
};

export default AddCategory;
