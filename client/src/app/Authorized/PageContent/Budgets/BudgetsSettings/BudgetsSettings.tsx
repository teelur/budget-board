import { Box, Stack } from "@mantine/core";
import { NumberInput } from "@teelur/budget-board-ui";
import { useField } from "@mantine/form";
import React from "react";
import { useTranslation } from "react-i18next";
import SettingsHeading from "~/components/SettingsHeading/SettingsHeading";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import { useUpdateUserSettingsMutation } from "~/hooks/mutations/userSettings/useUpdateUserSettingsMutation";
import SettingRow from "~/components/SettingRow/SettingRow";

const BudgetsSettings = (): React.ReactNode => {
  const { t } = useTranslation();
  const { budgetWarningThreshold } = useUserSettings();
  const updateUserSettingsMutation = useUpdateUserSettingsMutation();

  const budgetWarningThresholdField = useField<number>({
    initialValue: budgetWarningThreshold,
    validate: (value) =>
      value < 0 || value > 100
        ? t("budget_warning_threshold_invalid_message")
        : null,
  });

  const saveBudgetWarningThreshold = () => {
    const value = budgetWarningThresholdField.getValue();
    if (typeof value !== "number" || value < 0 || value > 100) {
      budgetWarningThresholdField.setValue(budgetWarningThreshold);
      return;
    }
    if (value !== budgetWarningThreshold) {
      updateUserSettingsMutation.mutate({ budgetWarningThreshold: value });
    }
  };

  const navItems = [{ path: "settings", label: t("settings") }];

  const activeItem = navItems.find((item) =>
    location.pathname.endsWith(item.path),
  );

  React.useEffect(() => {
    budgetWarningThresholdField.setValue(budgetWarningThreshold);
  }, [budgetWarningThreshold]);

  return (
    <Stack w="100%" p="0.5rem">
      <SettingsHeading
        title={t("budgets")}
        backTo="/budgets"
        activeItem={activeItem?.label}
      />
      <Box
        w={{ base: "100%", sm: "auto" }}
        maw={800}
        style={{ flex: 1, minWidth: 0 }}
      >
        <SettingRow
          title={t("budget_warning_threshold")}
          description={t("budget_warning_threshold_description")}
        >
          <NumberInput
            aria-label={t("budget_warning_threshold")}
            min={0}
            max={100}
            suffix="%"
            {...budgetWarningThresholdField.getInputProps()}
            onBlur={saveBudgetWarningThreshold}
          />
        </SettingRow>
      </Box>
    </Stack>
  );
};

export default BudgetsSettings;
