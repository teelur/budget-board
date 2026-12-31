import { Stack } from "@mantine/core";
import { Badge, Button, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import LinkLunchFlow from "./LinkLunchFlow/LinkLunchFlow";
import LunchFlowInstitutionCards from "./LunchFlowInstitutionCards/LunchFlowInstitutionCards";
import { useApplicationUserQuery } from "~/hooks/queries/useApplicationUserQuery";
import { useRemoveApiKeyMutation } from "~/hooks/mutations/lunchFlow/useRemoveApiKeyMutation";
import SettingRow from "~/components/SettingRow/SettingRow";

const LunchFlowAccountsContent = (): React.ReactNode => {
  const { t } = useTranslation();
  const applicationUserQuery = useApplicationUserQuery();
  const removeApiKeyMutation = useRemoveApiKeyMutation();

  if (applicationUserQuery.isPending) {
    return <Skeleton height={50} />;
  }

  const isConnected = Boolean(applicationUserQuery.data?.lunchFlowApiKey);

  return (
    <Stack gap="0.75rem">
      <SettingRow
        title={t("lunchflow")}
        description={t("lunchflow_description")}
        badge={
          isConnected && (
            <Badge variant="light" color="success" size="xs">
              {t("connected")}
            </Badge>
          )
        }
      >
        {isConnected ? (
          <Button
            variant="filled"
            color="error"
            size="compact-sm"
            w="100%"
            loading={removeApiKeyMutation.isPending}
            onClick={() => removeApiKeyMutation.mutate()}
          >
            {t("remove_lunchflow")}
          </Button>
        ) : (
          <LinkLunchFlow />
        )}
      </SettingRow>
      {isConnected && <LunchFlowInstitutionCards />}
    </Stack>
  );
};

export default LunchFlowAccountsContent;
