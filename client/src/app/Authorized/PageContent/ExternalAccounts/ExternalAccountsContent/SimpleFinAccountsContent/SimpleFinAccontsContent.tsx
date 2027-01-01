import { Stack } from "@mantine/core";
import { Badge, Button, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import SimpleFinOrganizationCards from "./SimpleFinOrganizationCards/SimpleFinOrganizationCards";
import LinkSimpleFin from "./LinkSimpleFin/LinkSimpleFin";
import { useApplicationUserQuery } from "~/hooks/queries/useApplicationUserQuery";
import { useRemoveAccessTokenMutation } from "~/hooks/mutations/simpleFin/useRemoveAccessTokenMutation";
import SettingRow from "~/components/SettingRow/SettingRow";

const SimpleFinAccountsContent = (): React.ReactNode => {
  const { t } = useTranslation();
  const applicationUserQuery = useApplicationUserQuery();
  const removeAccessTokenMutation = useRemoveAccessTokenMutation();

  if (applicationUserQuery.isPending) {
    return <Skeleton height={50} />;
  }

  const isConnected = Boolean(applicationUserQuery.data?.simpleFinAccessToken);

  return (
    <Stack gap="0.75rem">
      <SettingRow
        title={t("simplefin")}
        description={t("simplefin_description")}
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
            loading={removeAccessTokenMutation.isPending}
            onClick={() => removeAccessTokenMutation.mutate()}
          >
            {t("remove_simplefin")}
          </Button>
        ) : (
          <LinkSimpleFin />
        )}
      </SettingRow>
      {isConnected && <SimpleFinOrganizationCards />}
    </Stack>
  );
};

export default SimpleFinAccountsContent;
