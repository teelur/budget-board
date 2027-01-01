import { Stack } from "@mantine/core";
import { Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useApplicationUserQuery } from "~/hooks/queries/useApplicationUserQuery";
import InboxNotificationSettings from "./InboxNotificationSettings/InboxNotificationSettings";
import NotificationDestinations from "./NotificationDestinations/NotificationDestinations";
import { Divider } from "@teelur/budget-board-ui";

const SettingsNotifications = (): React.ReactNode => {
  const applicationUser = useApplicationUserQuery();

  if (applicationUser.isPending) {
    return <Skeleton height={300} />;
  }

  const isSuperuser = applicationUser.data?.isSuperuser === true;

  return (
    <Stack gap="1rem">
      <InboxNotificationSettings isSuperuser={isSuperuser} />
      <Divider />
      <NotificationDestinations isSuperuser={isSuperuser} />
    </Stack>
  );
};

export default SettingsNotifications;
