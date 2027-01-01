import { Stack } from "@mantine/core";
import { Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import TwoFactorAuth from "./TwoFactorAuth/TwoFactorAuth";
import OidcSettings from "./OidcSettings/OidcSettings";
import ResetPassword from "./ResetPassword/ResetPassword";
import CreatePassword from "./CreatePassword/CreatePassword";
import { useApplicationUserQuery } from "~/hooks/queries/useApplicationUserQuery";
import { Divider } from "@teelur/budget-board-ui";

const SettingsSecurity = (): React.ReactNode => {
  const applicationUserQuery = useApplicationUserQuery();

  const getPasswordManagementComponent = (): React.ReactNode => {
    if (applicationUserQuery.isPending) {
      return <Skeleton height={250} />;
    }

    if (!applicationUserQuery.data) {
      return null;
    }

    if (applicationUserQuery.data.hasLocalLogin) {
      return <ResetPassword />;
    } else {
      return <CreatePassword />;
    }
  };

  return (
    <Stack gap="0.75rem">
      <OidcSettings />
      <TwoFactorAuth />
      <Divider />
      {getPasswordManagementComponent()}
    </Stack>
  );
};

export default SettingsSecurity;
