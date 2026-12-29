import { Group, Stack } from "@mantine/core";
import {
  ActionIcon,
  BodyText,
  Button,
  Card,
  Checkbox,
} from "@teelur/budget-board-ui";
import { PencilIcon, Trash2Icon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { countVisibleEvents } from "~/helpers/notificationEvents";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { useNotificationDestinationMutations } from "~/hooks/mutations/useNotificationDestinationMutations";
import type { INotificationDestinationResponse } from "~/models/notificationDestination";

interface NotificationDestinationCardProps {
  destination: INotificationDestinationResponse;
  isSuperuser: boolean;
  onEdit: () => void;
  onDelete: () => void;
}

const NotificationDestinationCard = ({
  destination,
  isSuperuser,
  onEdit,
  onDelete,
}: NotificationDestinationCardProps): React.ReactNode => {
  const { t } = useTranslation();
  // Each card has its own mutations so pending states stay on that card.
  const { setEnabled, test } = useNotificationDestinationMutations();
  const eventCount = countVisibleEvents(destination.eventTypes, isSuperuser);

  return (
    <Card role="group" aria-label={destination.name}>
      <Group justify="space-between" gap="0.5rem">
        <Stack gap={0} miw={0}>
          <BodyText
            tone="primary"
            size="md"
            style={{ overflowWrap: "anywhere" }}
          >
            {destination.name}
          </BodyText>
          <BodyText tone="secondary" size="sm">
            {[
              t(`notification_provider_${destination.provider}`),
              t("notification_alert_count", { count: eventCount }),
              t(
                destination.includeFinancialDetails
                  ? "notification_financial_details_included"
                  : "notification_financial_details_hidden",
              ),
            ].join(" · ")}
          </BodyText>
          {eventCount === 0 && (
            <BodyText c="var(--bbui-color-warning)" size="sm">
              {t("notification_no_alerts_selected")}
            </BodyText>
          )}
        </Stack>
        <Group gap="0.5rem">
          <Checkbox
            label={t("enabled")}
            checked={destination.enabled}
            disabled={setEnabled.isPending}
            onChange={(event) =>
              setEnabled.mutate({
                id: destination.id,
                enabled: event.currentTarget.checked,
              })
            }
          />
          <Button
            size="compact-sm"
            variant="ghost"
            loading={test.isPending}
            onClick={() =>
              test.mutate(destination.id, {
                onSuccess: () =>
                  showNotification({
                    type: NotificationType.Success,
                    message: t("notification_test_sent"),
                  }),
              })
            }
          >
            {t("notification_send_test")}
          </Button>
          <ActionIcon
            variant="outline"
            color="primary"
            size="compact-sm"
            aria-label={t("notification_edit_destination_named", {
              name: destination.name,
            })}
            onClick={onEdit}
          >
            <PencilIcon size="1rem" />
          </ActionIcon>
          <ActionIcon
            variant="filled"
            color="error"
            size="compact-sm"
            aria-label={t("notification_delete_destination_named", {
              name: destination.name,
            })}
            onClick={onDelete}
          >
            <Trash2Icon size="1rem" />
          </ActionIcon>
        </Group>
      </Group>
    </Card>
  );
};

export default NotificationDestinationCard;
