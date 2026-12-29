import { Group, Stack } from "@mantine/core";
import { BodyText, Checkbox } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { getVisibleEventGroups } from "~/helpers/notificationEvents";
import type { NotificationEventType } from "~/models/notificationEvent";

interface NotificationEventChecklistProps {
  /** May include events hidden from this user; toggling leaves those selected. */
  value: readonly string[];
  isSuperuser: boolean;
  onToggle: (eventType: NotificationEventType, checked: boolean) => void;
  renderDetails?: (eventType: NotificationEventType) => React.ReactNode;
}

const NotificationEventChecklist = ({
  value,
  isSuperuser,
  onToggle,
  renderDetails,
}: NotificationEventChecklistProps): React.ReactNode => {
  const { t } = useTranslation();

  return (
    <Stack gap="0.75rem">
      {getVisibleEventGroups(isSuperuser).map((group) => (
        <Stack
          key={group.labelKey}
          gap="0.5rem"
          role="group"
          aria-label={t(group.labelKey)}
        >
          <BodyText tone="secondary" size="sm">
            {t(group.labelKey)}
          </BodyText>
          {group.eventTypes.map((eventType) => (
            <Group
              key={eventType}
              justify="space-between"
              align="flex-start"
              gap="0.5rem"
            >
              <Checkbox
                label={t(`notification_${eventType}`)}
                checked={value.includes(eventType)}
                onChange={(event) =>
                  onToggle(eventType, event.currentTarget.checked)
                }
              />
              {renderDetails?.(eventType)}
            </Group>
          ))}
        </Stack>
      ))}
    </Stack>
  );
};

export default NotificationEventChecklist;
