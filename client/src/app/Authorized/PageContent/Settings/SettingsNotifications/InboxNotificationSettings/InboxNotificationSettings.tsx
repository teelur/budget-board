import { Stack } from "@mantine/core";
import { BodyText, Checkbox, Divider, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useInboxNotificationMutations } from "~/hooks/mutations/useInboxNotificationMutations";
import { useInboxPreferencesQuery } from "~/hooks/queries/useInboxPreferencesQuery";
import {
  notificationEventTypes,
  type NotificationEventType,
} from "~/models/notificationEvent";
import LargeTransactionThresholdInput from "../LargeTransactionThresholdInput/LargeTransactionThresholdInput";
import ReminderLeadTimeInput from "../ReminderLeadTimeInput/ReminderLeadTimeInput";
import { getVisibleEventGroups } from "~/helpers/notificationEvents";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import SettingRow from "~/components/SettingRow/SettingRow";
import SettingSectionHeading from "~/components/SettingSectionHeading/SettingSectionHeading";

interface InboxNotificationSettingsProps {
  isSuperuser: boolean;
}

const InboxNotificationSettings = ({
  isSuperuser,
}: InboxNotificationSettingsProps): React.ReactNode => {
  const { t } = useTranslation();
  const { largeTransactionThreshold } = useUserSettings();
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
    <Stack gap="0.75rem">
      <SettingSectionHeading
        title={t("notification_inbox_events")}
        description={t("notification_inbox_settings_description")}
      />
      {preferences.isPending ? (
        <Skeleton height={300} />
      ) : preferences.isError ? (
        <BodyText tone="muted" size="sm" ta="center">
          {t("notification_inbox_settings_error")}
        </BodyText>
      ) : (
        <>
          {getVisibleEventGroups(isSuperuser).map((group) => (
            <React.Fragment key={group.labelKey}>
              <SettingRow layout="list" title={t(group.labelKey)}>
                <Stack gap="0.5rem" role="group" aria-label={t(group.labelKey)}>
                  {group.eventTypes.map((eventType) => (
                    <Checkbox
                      key={eventType}
                      label={t(`notification_${eventType}`)}
                      checked={enabledEventTypes.includes(eventType)}
                      onChange={(event) =>
                        toggleEvent(eventType, event.currentTarget.checked)
                      }
                    />
                  ))}
                </Stack>
              </SettingRow>
              <Divider />
            </React.Fragment>
          ))}
          <SettingRow
            title={t("notification_large_transaction_threshold")}
            description={
              largeTransactionThreshold === null
                ? t("notification_large_transaction_threshold_unset")
                : t("notification_large_transaction_threshold_description")
            }
          >
            <LargeTransactionThresholdInput />
          </SettingRow>
          <SettingRow
            title={t("notification_recurring_reminder_days")}
            description={t("notification_recurring_reminder_days_hint")}
          >
            <ReminderLeadTimeInput />
          </SettingRow>
          <BodyText tone="muted" size="sm">
            {t("notification_shared_settings_description")}
          </BodyText>
        </>
      )}
    </Stack>
  );
};

export default InboxNotificationSettings;
