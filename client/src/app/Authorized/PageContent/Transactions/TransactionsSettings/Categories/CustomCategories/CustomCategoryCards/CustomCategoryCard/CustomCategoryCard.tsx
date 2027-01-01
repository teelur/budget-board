import { Flex, Group, Stack } from "@mantine/core";
import {
  ActionIcon,
  Badge,
  BodyText,
  Button,
  Card,
  CategorySelect,
  LoadingOverlay,
  SegmentedControl,
  TextInput,
} from "@teelur/budget-board-ui";
import { useField } from "@mantine/form";
import { CornerDownRight, PencilIcon, TrashIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { useDeleteTransactionCategoryMutation } from "~/hooks/mutations/transactionCategories/useDeleteTransactionCategoryMutation";
import { useUpdateTransactionCategoryMutation } from "~/hooks/mutations/transactionCategories/useUpdateTransactionCategoryMutation";
import { useGoalsQuery } from "~/hooks/queries/useGoalsQuery";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { CategoryTypes, ICategoryResponse } from "~/models/category";
import { useTransactionCategories } from "~/providers/TransactionCategoryProvider/TransactionCategoryProvider";

interface CustomCategoryCardProps {
  category: ICategoryResponse;
  isBuiltIn?: boolean;
  isChildCard?: boolean;
}

const CustomCategoryCard = (
  props: CustomCategoryCardProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { allTransactionCategories } = useTransactionCategories();
  const updateTransactionCategoryMutation =
    useUpdateTransactionCategoryMutation();
  const deleteTransactionCategoryMutation =
    useDeleteTransactionCategoryMutation();

  const goalsQuery = useGoalsQuery();

  const [isEditing, setIsEditing] = React.useState(false);
  const [isChildCategory, setIsChildCategory] = React.useState(
    props.category.parent !== "",
  );

  const nameField = useField<string>({
    initialValue: props.category.value,
    validate: (value) =>
      value.trim().length === 0 ? t("name_is_required") : null,
  });

  const parentField = useField<string>({
    initialValue: props.category.parent,
  });

  const categoryTypeField = useField<string>({
    initialValue: props.category.categoryType,
  });

  // A category that a goal uses, directly or through a subcategory, is deleted with the goal.
  const linkedGoal = goalsQuery.data?.find((goal) =>
    allTransactionCategories.some(
      (c) =>
        c.id === goal.categoryID &&
        (c.id === props.category.id ||
          c.parent.toLowerCase() === props.category.value.toLowerCase()),
    ),
  );

  const parentCategories = allTransactionCategories.filter(
    (c) => c.parent === "",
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

  const handleSave = async () => {
    await nameField.validate();
    if (nameField.error) return;
    updateTransactionCategoryMutation.mutate({
      id: props.category.id,
      value: nameField.getValue(),
      parent: isChildCategory ? parentField.getValue() : "",
      categoryType: getCategoryTypeForSubmit(),
    });
    setIsEditing(false);
  };

  const handleCancel = () => {
    nameField.setValue(props.category.value);
    parentField.setValue(props.category.parent);
    categoryTypeField.setValue(props.category.categoryType);
    setIsChildCategory(props.category.parent !== "");
    setIsEditing(false);
  };

  if (isEditing && !props.isBuiltIn) {
    return (
      <Group w="100%" maw={600} wrap="nowrap">
        {props.isChildCard && <CornerDownRight />}
        <Card flex={1}>
          <LoadingOverlay
            visible={
              updateTransactionCategoryMutation.isPending ||
              deleteTransactionCategoryMutation.isPending
            }
          />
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
                  {t("classification")}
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
                  aria-label={t("classification")}
                />
              </Stack>
            )}
            <Group justify="flex-end" gap="0.5rem">
              <Button
                variant="filled"
                color="neutral"
                size="xs"
                flex="1 1 0"
                onClick={handleCancel}
              >
                {t("cancel")}
              </Button>
              <Button
                variant="filled"
                color="primary"
                size="xs"
                flex="1 1 0"
                onClick={handleSave}
              >
                {t("save")}
              </Button>
            </Group>
          </Stack>
        </Card>
      </Group>
    );
  }

  return (
    <Group w="100%" maw={600} wrap="nowrap">
      {props.isChildCard && <CornerDownRight />}
      <Card flex={1} py="0.25rem" px="0.5rem">
        <Group justify="space-between">
          <Group gap="0.5rem">
            <BodyText
              tone={props.isBuiltIn ? "secondary" : "primary"}
              size="sm"
              fw={500}
            >
              {props.category.value}
            </BodyText>
            {props.isBuiltIn && (
              <Badge variant="light" color="primary" size="xs">
                {t("built_in")}
              </Badge>
            )}
            {props.category.categoryType === CategoryTypes.Income ? (
              <Badge variant="filled" color="success" size="xs">
                {t("income")}
              </Badge>
            ) : (
              <Badge variant="filled" color="error" size="xs">
                {t("expense")}
              </Badge>
            )}
          </Group>
          <Flex justify="flex-end" flex="1 1 auto" gap="0.25rem">
            {!props.isBuiltIn && (
              <>
                <ActionIcon
                  variant="ghost"
                  color="primary"
                  size="compact-sm"
                  onClick={() => setIsEditing(true)}
                >
                  <PencilIcon size="1rem" />
                </ActionIcon>
                <ActionIcon
                  variant="filled"
                  color="error"
                  size="compact-sm"
                  onClick={() => {
                    if (linkedGoal) {
                      showNotification({
                        type: NotificationType.Error,
                        message: t("category_used_by_goal_message", {
                          category: props.category.value,
                          goal: linkedGoal.name,
                        }),
                      });
                    } else if (!props.isBuiltIn) {
                      deleteTransactionCategoryMutation.mutate(
                        props.category.id,
                      );
                    }
                  }}
                >
                  <TrashIcon size="1rem" />
                </ActionIcon>
              </>
            )}
          </Flex>
        </Group>
      </Card>
    </Group>
  );
};

export default CustomCategoryCard;
