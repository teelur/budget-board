import { Group, Stack } from "@mantine/core";
import { useDisclosure } from "@mantine/hooks";
import {
  BodyText,
  Button,
  Modal,
  SegmentedControl,
  Skeleton,
} from "@teelur/budget-board-ui";
import { PlusIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import RecurringRuleForm from "~/components/RecurringRuleForm/RecurringRuleForm";
import SettingsHeading from "~/components/SettingsHeading/SettingsHeading";
import { useRecurringRulesQuery } from "~/hooks/queries/useRecurringRulesQuery";
import RecurringCalendar from "./RecurringCalendar/RecurringCalendar";
import RecurringMonth from "./RecurringMonth/RecurringMonth";
import RecurringRuleCard from "./RecurringRuleCard/RecurringRuleCard";
import RecurringRuleDetails from "./RecurringRuleDetails/RecurringRuleDetails";

type RecurringView = "month" | "calendar" | "rules";

const RecurringTransactions = (): React.ReactNode => {
  const { t } = useTranslation();
  const [view, setView] = React.useState<RecurringView>("month");
  const [formOpened, { open: openForm, close: closeForm }] =
    useDisclosure(false);
  const [detailsOpened, { open: openDetails, close: closeDetails }] =
    useDisclosure(false);
  const [editingRuleID, setEditingRuleID] = React.useState<string>();
  const [detailsRuleID, setDetailsRuleID] = React.useState<string>();
  const rulesQuery = useRecurringRulesQuery();

  const rules = rulesQuery.data ?? [];
  const editingRule = rules.find((rule) => rule.id === editingRuleID);

  const openCreate = () => {
    setEditingRuleID(undefined);
    openForm();
  };
  const openEdit = (ruleID: string) => {
    setEditingRuleID(ruleID);
    openForm();
  };
  const openRuleDetails = (ruleID: string) => {
    setDetailsRuleID(ruleID);
    openDetails();
  };

  const renderRules = () => {
    if (rulesQuery.isPending) {
      return <Skeleton height={50} />;
    }

    return rules.length === 0 ? (
      <BodyText tone="muted" size="sm" ta="center" p="1rem">
        {t("no_recurring_rules")}
      </BodyText>
    ) : (
      rules.map((rule) => (
        <RecurringRuleCard
          key={rule.id}
          rule={rule}
          onEdit={() => openEdit(rule.id)}
          onOpenDetails={() => openRuleDetails(rule.id)}
        />
      ))
    );
  };

  return (
    <Stack w="100%" maw={800} p="0.5rem" gap="0.75rem">
      <Group justify="space-between">
        <SettingsHeading
          title={t("transactions")}
          backTo="/transactions"
          activeItem={t("recurring_transactions")}
        />
        <Button
          variant="filled"
          color="primary"
          size="compact-sm"
          rightSection={<PlusIcon size="1rem" />}
          onClick={openCreate}
        >
          {t("add_recurring_rule")}
        </Button>
      </Group>
      <SegmentedControl
        color="secondary"
        size="sm"
        fullWidth
        aria-label={t("recurring_view")}
        data={[
          { value: "month", label: t("recurring_this_month") },
          { value: "calendar", label: t("recurring_calendar") },
          { value: "rules", label: t("recurring_all_rules") },
        ]}
        value={view}
        onChange={(value) => setView(value as RecurringView)}
      />
      {view === "month" && (
        <RecurringMonth onEdit={openEdit} onOpenDetails={openRuleDetails} />
      )}
      {view === "calendar" && (
        <RecurringCalendar onEdit={openEdit} onOpenDetails={openRuleDetails} />
      )}
      {view === "rules" && <Stack gap="0.5rem">{renderRules()}</Stack>}
      <Modal
        opened={formOpened}
        onClose={closeForm}
        title={editingRule ? t("edit_recurring_rule") : t("add_recurring_rule")}
      >
        <RecurringRuleForm
          key={editingRule?.id ?? "new"}
          rule={editingRule}
          onSuccess={closeForm}
          onCancel={closeForm}
        />
      </Modal>
      <RecurringRuleDetails
        key={detailsRuleID}
        rule={rules.find((rule) => rule.id === detailsRuleID)}
        opened={detailsOpened}
        onClose={closeDetails}
      />
    </Stack>
  );
};

export default RecurringTransactions;
