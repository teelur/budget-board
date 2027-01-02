import { Button } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import SettingRow from "~/components/SettingRow/SettingRow";
import { useRunAutomaticTransactionCategorizerMutation } from "~/hooks/mutations/automaticTransactionCategorizer/useRunAutomaticTransactionCategorizerMutation";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

const RunAutoCategorizer = (): React.ReactNode => {
  const { t } = useTranslation();
  const { autoCategorizerLastTrained } = useUserSettings();
  const runAutomaticTransactionCategorizerMutation =
    useRunAutomaticTransactionCategorizerMutation();

  return (
    <SettingRow
      title={t("run_auto_categorizer")}
      description={t("run_auto_categorizer_description")}
    >
      <Button
        variant="filled"
        color="primary"
        size="compact-sm"
        w="100%"
        disabled={autoCategorizerLastTrained == null}
        loading={runAutomaticTransactionCategorizerMutation.isPending}
        onClick={() => runAutomaticTransactionCategorizerMutation.mutate()}
      >
        {t("run_auto_categorizer_button")}
      </Button>
    </SettingRow>
  );
};

export default RunAutoCategorizer;
