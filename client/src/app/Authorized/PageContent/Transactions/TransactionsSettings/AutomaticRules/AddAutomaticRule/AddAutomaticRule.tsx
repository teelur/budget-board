import { useDisclosure } from "@mantine/hooks";
import { Stack } from "@mantine/core";
import { Button, Modal } from "@teelur/budget-board-ui";
import React from "react";
import { NotificationType, showNotification } from "~/helpers/notifications";
import {
  FieldToOperatorType,
  IRuleParameterEdit,
  Operators,
  OperatorTypes,
  TransactionFields,
} from "~/models/automaticRule";
import { getDefaultAction, hasEmptyTagAction } from "~/helpers/automaticRules";

import EditableAutomaticRuleContent from "../EditableAutomaticRuleContent/EditableAutomaticRuleContent";
import { useTranslation } from "react-i18next";
import { useCreateAutomaticRuleMutation } from "~/hooks/mutations/automaticRules/useCreateAutomaticRuleMutation";
import { useRunAutomaticRuleMutation } from "~/hooks/mutations/automaticRules/useRunAutomaticRuleMutation";
import { PlayIcon, PlusIcon } from "lucide-react";
import { ModalActions } from "~/components/ModalActions/ModalActions";

const AddAutomaticRule = (): React.ReactNode => {
  const defaultField =
    TransactionFields.find((field) => field.value === "merchant")?.value ?? "";

  const [conditionItems, setConditionItems] = React.useState<
    IRuleParameterEdit[]
  >([
    {
      field: defaultField,
      operator:
        Operators.filter((op) =>
          op.type.includes(
            FieldToOperatorType.get(defaultField) ?? OperatorTypes.STRING,
          ),
        )
          .map((op) => op.value)
          .at(0) ?? "",
      value: "",
    },
  ]);

  const [actionItems, setActionItems] = React.useState<IRuleParameterEdit[]>([
    getDefaultAction(),
  ]);

  const { t } = useTranslation();
  const [opened, { open, close }] = useDisclosure(false);
  const createAutomaticRuleMutation = useCreateAutomaticRuleMutation();
  const runAutomaticRuleMutation = useRunAutomaticRuleMutation();

  const hasValidActions = (): boolean => {
    if (!hasEmptyTagAction(actionItems)) {
      return true;
    }

    showNotification({
      message: t("at_least_one_tag_required"),
      type: NotificationType.Error,
    });
    return false;
  };

  const handleClose = () => {
    setConditionItems([
      {
        field: defaultField,
        operator:
          Operators.filter((op) =>
            op.type.includes(
              FieldToOperatorType.get(defaultField) ?? OperatorTypes.STRING,
            ),
          )
            .map((op) => op.value)
            .at(0) ?? "",
        value: "",
      },
    ]);
    setActionItems([getDefaultAction()]);
    close();
  };

  const onAddRuleClick = () => {
    if (!hasValidActions()) {
      return;
    }

    const newAutomaticRule = {
      conditions: conditionItems.map((item) => ({
        field: item.field,
        operator: item.operator,
        value: item.value,
      })),
      actions: actionItems.map((item) => ({
        field: item.field,
        operator: item.operator,
        value: item.value,
      })),
    };

    createAutomaticRuleMutation.mutate(newAutomaticRule, {
      onSuccess: handleClose,
    });
  };

  const onRunRuleClick = () => {
    if (!hasValidActions()) {
      return;
    }

    runAutomaticRuleMutation.mutate({
      conditions: conditionItems.map((item) => ({
        field: item.field,
        operator: item.operator,
        value: item.value,
      })),
      actions: actionItems.map((item) => ({
        field: item.field,
        operator: item.operator,
        value: item.value,
      })),
    });
  };

  return (
    <>
      <Button
        variant="filled"
        color="primary"
        size="compact-sm"
        leftSection={<PlusIcon size="1rem" />}
        onClick={open}
      >
        {t("add_rule")}
      </Button>
      <Modal
        size="40rem"
        opened={opened}
        onClose={handleClose}
        closeOnClickOutside={false}
        closeOnEscape={false}
        title={t("add_rule")}
      >
        <Stack gap="0.75rem">
          <EditableAutomaticRuleContent
            conditionItems={conditionItems}
            actionItems={actionItems}
            setConditionItems={setConditionItems}
            setActionItems={setActionItems}
          />
          <Button
            variant="filled"
            color="secondary"
            size="compact-sm"
            rightSection={<PlayIcon size="0.8rem" />}
            loading={runAutomaticRuleMutation.isPending}
            onClick={onRunRuleClick}
          >
            {t("run_rule")}
          </Button>
          <ModalActions
            actionLabel={t("add_rule")}
            isPending={createAutomaticRuleMutation.isPending}
            onAction={onAddRuleClick}
            onCancel={handleClose}
          />
        </Stack>
      </Modal>
    </>
  );
};

export default AddAutomaticRule;
