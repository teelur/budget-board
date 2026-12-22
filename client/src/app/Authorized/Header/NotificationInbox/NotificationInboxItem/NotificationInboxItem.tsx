import { Box, Group, Stack } from "@mantine/core";
import { ActionIcon, BodyText } from "@teelur/budget-board-ui";
import { Trash2Icon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import type { IInboxNotificationResponse } from "~/models/inboxNotification";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import TransactionNotificationDetails from "./TransactionNotificationDetails/TransactionNotificationDetails";
import classes from "./NotificationInboxItem.module.css";

interface NotificationInboxItemProps {
  item: IInboxNotificationResponse;
  onMarkRead: (id: string) => void;
  onDelete: (id: string) => void;
}

const NotificationInboxItem = ({
  item,
  onMarkRead,
  onDelete,
}: NotificationInboxItemProps): React.ReactNode => {
  const { t, i18n } = useTranslation();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const updateLink =
    item.type === "app_update_available" &&
    item.link?.startsWith("https://github.com/teelur/budget-board/")
      ? item.link
      : null;

  return (
    <Box className={classes.item}>
      <Group justify="space-between" gap="0.25rem" wrap="nowrap">
        <Stack gap="0" style={{ flex: 1, minWidth: 0 }}>
          <button
            type="button"
            className={classes.notification}
            onClick={() => {
              if (!item.readAt) {
                onMarkRead(item.id);
              }
            }}
          >
            <Stack gap="0.125rem">
              <BodyText tone="primary" size="sm" fw={500}>
                {!item.readAt && (
                  <>
                    <span className={classes.unreadDot} aria-hidden="true" />
                    <span className={classes.visuallyHidden}>
                      {t("notification_inbox_unread")}
                    </span>
                  </>
                )}
                {isPrivacyModeEnabled
                  ? t(`notification_${item.type}`)
                  : updateLink
                    ? item.message.replace(updateLink, "").trim()
                    : item.message}
              </BodyText>
              {!isPrivacyModeEnabled &&
                (item.transactionSummary ? (
                  <TransactionNotificationDetails
                    summary={item.transactionSummary}
                  />
                ) : (
                  item.details && (
                    <BodyText
                      size="sm"
                      tone="secondary"
                      className={classes.details}
                    >
                      {item.details}
                    </BodyText>
                  )
                ))}
              <BodyText size="xs" tone="muted" fw={500}>
                {new Date(item.createdAt).toLocaleString(i18n.language)}
              </BodyText>
            </Stack>
          </button>
          {updateLink && (
            <a
              href={updateLink}
              target="_blank"
              rel="noopener noreferrer"
              className={classes.link}
              onClick={() => {
                if (!item.readAt) onMarkRead(item.id);
              }}
            >
              {t("view_update")}
            </a>
          )}
        </Stack>
        <Group style={{ alignSelf: "stretch" }}>
          <ActionIcon
            variant="ghost"
            color="error"
            size="compact-sm"
            h="100%"
            aria-label={t("notification_inbox_delete_one")}
            onClick={() => onDelete(item.id)}
          >
            <Trash2Icon size={16} />
          </ActionIcon>
        </Group>
      </Group>
    </Box>
  );
};

export default NotificationInboxItem;
