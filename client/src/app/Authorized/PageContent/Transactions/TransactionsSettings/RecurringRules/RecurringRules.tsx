import { Group, Stack } from "@mantine/core";
import {
  BodyText,
  Button,
  HeadingText,
  Modal,
  Skeleton,
} from "@teelur/budget-board-ui";
import { useDisclosure } from "@mantine/hooks";
import { PlusIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import RecurringRuleForm from "~/components/RecurringRuleForm/RecurringRuleForm";
import { useRecurringRulesQuery } from "~/hooks/queries/useRecurringRulesQuery";
import { IRecurringRuleResponse } from "~/models/recurringRule";
import RecurringRuleCard from "./RecurringRuleCard/RecurringRuleCard";

const RecurringRules = (): React.ReactNode => {
  const { t } = useTranslation();
  const [opened, { open, close }] = useDisclosure(false);
  const [editingRule, setEditingRule] =
    React.useState<IRecurringRuleResponse>();
  const rulesQuery = useRecurringRulesQuery();

  const openCreate = () => {
    setEditingRule(undefined);
    open();
  };

  const openEdit = (rule: IRecurringRuleResponse) => {
    setEditingRule(rule);
    open();
  };

  return (
    <Stack gap="0.5rem">
      <Stack gap="0.25rem">
        <HeadingText tone="heading" level={4}>
          {t("recurring_rules")}
        </HeadingText>
        <BodyText tone="secondary" size="sm">
          {t("recurring_rules_description")}
        </BodyText>
      </Stack>
      <Button
        variant="filled"
        color="primary"
        size="compact-sm"
        fullWidth
        rightSection={<PlusIcon size="1rem" />}
        onClick={openCreate}
      >
        {t("add_recurring_rule")}
      </Button>
      {rulesQuery.isPending ? (
        <Skeleton height={50} />
      ) : rulesQuery.data?.length ? (
        rulesQuery.data.map((rule) => (
          <RecurringRuleCard key={rule.id} rule={rule} onEdit={openEdit} />
        ))
      ) : (
        <Group justify="center" p="1rem">
          <BodyText tone="muted" size="sm">
            {t("no_recurring_rules")}
          </BodyText>
        </Group>
      )}
      <Modal
        opened={opened}
        onClose={close}
        title={editingRule ? t("edit_recurring_rule") : t("add_recurring_rule")}
      >
        <RecurringRuleForm
          key={editingRule?.id ?? "new"}
          rule={editingRule}
          onSuccess={close}
          onCancel={close}
        />
      </Modal>
    </Stack>
  );
};

export default RecurringRules;
