import { Divider, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useApplicationUserQuery } from "~/hooks/queries/useApplicationUserQuery";
import DisconnectOidcContent from "./DisconnectOidcContent.tsx/DisconnectOidcContent";
import ConnectOidcContent from "./ConnectOidcContent/ConnectOidcContent";
import { getProjectEnvVariables } from "~/shared/projectEnvVariables";
import SettingRow from "~/components/SettingRow/SettingRow";

const OidcSettings = (): React.ReactNode => {
  const { t } = useTranslation();
  const applicationUserQuery = useApplicationUserQuery();
  const { envVariables } = getProjectEnvVariables();

  if (applicationUserQuery.isPending) {
    return <Skeleton height={100} />;
  }

  if (envVariables.VITE_OIDC_ENABLED?.toLowerCase() !== "true") {
    return null;
  }

  return (
    <>
      <SettingRow
        title={t("oidc_settings")}
        description={t("oidc_settings_description")}
      >
        {applicationUserQuery.data?.hasOidcLogin ? (
          <DisconnectOidcContent />
        ) : (
          <ConnectOidcContent />
        )}
      </SettingRow>
      <Divider />
    </>
  );
};

export default OidcSettings;
