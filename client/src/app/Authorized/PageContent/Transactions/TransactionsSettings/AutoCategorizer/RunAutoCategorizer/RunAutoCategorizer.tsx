import { Stack } from "@mantine/core";
import { BodyText, Button } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useRunAutomaticTransactionCategorizerMutation } from "~/hooks/mutations/automaticTransactionCategorizer/useRunAutomaticTransactionCategorizerMutation";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

const RunAutoCategorizer = (): React.ReactNode => {
  const { t } = useTranslation();
  const { autoCategorizerModelOID } = useUserSettings();
  const runAutomaticTransactionCategorizerMutation =
    useRunAutomaticTransactionCategorizerMutation();

  return (
    <Stack gap={0}>
      <BodyText tone="primary" size="md" fw={500}>
        {t("run_auto_categorizer")}
      </BodyText>
      <BodyText tone="secondary" size="sm">
        {t("run_auto_categorizer_description")}
      </BodyText>
      <Button
        variant="filled"
        color="primary"
        size="compact-sm"
        disabled={autoCategorizerModelOID == null}
        loading={runAutomaticTransactionCategorizerMutation.isPending}
        onClick={() => runAutomaticTransactionCategorizerMutation.mutate()}
      >
        {t("run_auto_categorizer_button")}
      </Button>
    </Stack>
  );
};

export default RunAutoCategorizer;
