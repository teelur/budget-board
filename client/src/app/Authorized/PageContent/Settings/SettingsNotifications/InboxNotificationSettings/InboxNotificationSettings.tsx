import { Stack } from "@mantine/core";
import { useField } from "@mantine/form";
import {
  BodyText,
  Button,
  MultiSelect,
  Skeleton,
} from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { useInboxNotificationMutations } from "~/hooks/mutations/useInboxNotificationMutations";
import { useInboxPreferencesQuery } from "~/hooks/queries/useInboxPreferencesQuery";
import {
  notificationEventTypes,
  type NotificationEventType,
} from "~/models/notificationEvent";

interface InboxNotificationSettingsFormProps {
  enabledEventTypes: NotificationEventType[];
}

const InboxNotificationSettingsForm = ({
  enabledEventTypes,
}: InboxNotificationSettingsFormProps): React.ReactNode => {
  const { t } = useTranslation();
  const events = useField<string[]>({ initialValue: enabledEventTypes });
  const { savePreferences } = useInboxNotificationMutations();

  return (
    <Stack gap="xs">
      <MultiSelect
        label={t("notification_inbox_events")}
        description={t("notification_inbox_events_description")}
        data={notificationEventTypes.map((type) => ({
          value: type,
          label: t(`notification_${type}`),
        }))}
        {...events.getInputProps()}
      />
      <Button
        size="xs"
        variant="filled"
        color="primary"
        loading={savePreferences.isPending}
        onClick={() =>
          savePreferences.mutate(
            notificationEventTypes.filter((type) =>
              events.getValue().includes(type),
            ),
          )
        }
      >
        {t("save")}
      </Button>
    </Stack>
  );
};

const InboxNotificationSettings = (): React.ReactNode => {
  const { t } = useTranslation();
  const preferences = useInboxPreferencesQuery();
  if (preferences.isPending) {
    return <Skeleton height={80} />;
  }
  if (preferences.isError) {
    return (
      <BodyText tone="muted" size="sm">
        {t("notification_inbox_settings_error")}
      </BodyText>
    );
  }
  return (
    <InboxNotificationSettingsForm
      enabledEventTypes={preferences.data.enabledEventTypes}
    />
  );
};

export default InboxNotificationSettings;
