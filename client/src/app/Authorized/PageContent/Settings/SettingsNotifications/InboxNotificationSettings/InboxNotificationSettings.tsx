import { Stack } from "@mantine/core";
import { BodyText, Card, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useInboxNotificationMutations } from "~/hooks/mutations/useInboxNotificationMutations";
import { useInboxPreferencesQuery } from "~/hooks/queries/useInboxPreferencesQuery";
import {
  notificationEventTypes,
  type NotificationEventType,
} from "~/models/notificationEvent";
import LargeTransactionThresholdInput from "../LargeTransactionThresholdInput/LargeTransactionThresholdInput";
import NotificationEventChecklist from "../NotificationEventChecklist/NotificationEventChecklist";
import ReminderLeadTimeInput from "../ReminderLeadTimeInput/ReminderLeadTimeInput";

interface InboxNotificationSettingsProps {
  isSuperuser: boolean;
}

const renderEventSetting = (
  eventType: NotificationEventType,
): React.ReactNode => {
  switch (eventType) {
    case "large_transactions_added":
      return <LargeTransactionThresholdInput />;
    case "recurring_reminder":
      return <ReminderLeadTimeInput />;
    default:
      return null;
  }
};

const InboxNotificationSettings = ({
  isSuperuser,
}: InboxNotificationSettingsProps): React.ReactNode => {
  const { t } = useTranslation();
  const preferences = useInboxPreferencesQuery();
  const { savePreferences } = useInboxNotificationMutations();
  // Shown until the latest change settles, then the saved preferences apply.
  const [unsavedEventTypes, setUnsavedEventTypes] = React.useState<
    NotificationEventType[] | null
  >(null);
  const enabledEventTypes =
    unsavedEventTypes ?? preferences.data?.enabledEventTypes ?? [];

  const toggleEvent = (eventType: NotificationEventType, checked: boolean) => {
    const updated = notificationEventTypes.filter((type) =>
      type === eventType ? checked : enabledEventTypes.includes(type),
    );
    setUnsavedEventTypes(updated);
    // React Query only runs this callback for the most recent call.
    savePreferences.mutate(updated, {
      onSettled: () => setUnsavedEventTypes(null),
    });
  };

  return (
    <Stack gap="0.5rem">
      <Stack gap={0}>
        <BodyText tone="primary" size="md" fw={500}>
          {t("notification_inbox_events")}
        </BodyText>
        <BodyText tone="secondary" size="sm">
          {t("notification_inbox_settings_description")}
        </BodyText>
      </Stack>
      {preferences.isPending ? (
        <Skeleton height={300} />
      ) : preferences.isError ? (
        <BodyText tone="muted" size="sm" ta="center">
          {t("notification_inbox_settings_error")}
        </BodyText>
      ) : (
        <Card>
          <Stack gap="0.75rem">
            <NotificationEventChecklist
              value={enabledEventTypes}
              isSuperuser={isSuperuser}
              onToggle={toggleEvent}
              renderDetails={renderEventSetting}
            />
            <BodyText tone="muted" size="sm">
              {t("notification_shared_settings_description")}
            </BodyText>
          </Stack>
        </Card>
      )}
    </Stack>
  );
};

export default InboxNotificationSettings;
