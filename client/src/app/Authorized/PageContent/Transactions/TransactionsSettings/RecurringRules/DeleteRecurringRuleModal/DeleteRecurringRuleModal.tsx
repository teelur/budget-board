import { Stack } from "@mantine/core";
import { BodyText, Modal } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { ModalActions } from "~/components/ModalActions/ModalActions";
import { useDeleteRecurringRuleMutation } from "~/hooks/mutations/recurringRules/useDeleteRecurringRuleMutation";
import { IRecurringRuleResponse } from "~/models/recurringRule";

interface DeleteRecurringRuleModalProps {
  rule: IRecurringRuleResponse;
  opened: boolean;
  onClose: () => void;
}

const DeleteRecurringRuleModal = (
  props: DeleteRecurringRuleModalProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const deleteMutation = useDeleteRecurringRuleMutation();

  return (
    <Modal
      opened={props.opened}
      onClose={props.onClose}
      title={t("delete_recurring_rule")}
    >
      <Stack>
        <BodyText tone="secondary" size="sm">
          {t("confirm_delete_recurring_rule_message", {
            name: props.rule.merchantName || t("any_merchant"),
          })}
        </BodyText>
        <ModalActions
          actionColor="error"
          actionLabel={t("delete")}
          isPending={deleteMutation.isPending}
          onAction={() =>
            deleteMutation.mutate(props.rule.id, { onSuccess: props.onClose })
          }
          onCancel={props.onClose}
        />
      </Stack>
    </Modal>
  );
};

export default DeleteRecurringRuleModal;
