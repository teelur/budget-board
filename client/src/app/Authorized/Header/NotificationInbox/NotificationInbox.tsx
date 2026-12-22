import { Group, Indicator, Stack } from "@mantine/core";
import {
  ActionIcon,
  BodyText,
  Button,
  HeadingText,
  Modal,
  Popover,
  Skeleton,
} from "@teelur/budget-board-ui";
import { BellIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { ModalActions } from "~/components/ModalActions/ModalActions";
import { useInboxNotificationMutations } from "~/hooks/mutations/useInboxNotificationMutations";
import {
  useInboxNotificationsQuery,
  useInboxUnreadCountQuery,
} from "~/hooks/queries/useInboxNotificationsQuery";
import { useInboxNotificationUpdates } from "~/hooks/useInboxNotificationUpdates";
import NotificationInboxItem from "./NotificationInboxItem/NotificationInboxItem";
import classes from "./NotificationInbox.module.css";

const NotificationInbox = (): React.ReactNode => {
  const { t } = useTranslation();
  const [opened, setOpened] = React.useState(false);
  const [confirmDelete, setConfirmDelete] = React.useState(false);
  const pendingIds = React.useRef(new Set<string>());
  const connected = useInboxNotificationUpdates();
  const count = useInboxUnreadCountQuery();
  const inbox = useInboxNotificationsQuery(opened);
  const { markRead, markAllRead, remove, removeAll } =
    useInboxNotificationMutations();
  const { mutateAsync: markReadMutation } = markRead;
  const items = React.useMemo(
    () => inbox.data?.pages.flatMap((page) => page.items) ?? [],
    [inbox.data],
  );

  const markIdsRead = React.useCallback(
    (ids: string[]) => {
      const newIds = [...new Set(ids)].filter(
        (id) => !pendingIds.current.has(id),
      );
      for (let index = 0; index < newIds.length; index += 100) {
        const batch = newIds.slice(index, index + 100);
        batch.forEach((id) => pendingIds.current.add(id));
        void markReadMutation(batch)
          .finally(() => batch.forEach((id) => pendingIds.current.delete(id)))
          .catch(() => {
            // The mutation's onError handler reports the failure.
          });
      }
    },
    [markReadMutation],
  );

  const closeInbox = React.useCallback(() => setOpened(false), []);
  const markNotificationRead = React.useCallback(
    (id: string) => markIdsRead([id]),
    [markIdsRead],
  );
  const countValue = count.data ?? 0;

  return (
    <>
      <Popover
        opened={opened}
        onChange={(value) => {
          if (value) {
            setOpened(true);
          } else {
            closeInbox();
          }
        }}
        position="bottom-end"
        width={"min(24rem, calc(100vw - 1rem))"}
        trapFocus
        returnFocus
        withArrow
      >
        <Popover.Target>
          <ActionIcon
            variant="ghost"
            color="contrast"
            size="sm"
            className={classes.bell}
            aria-label={
              count.isError
                ? t("notification_inbox_count_unavailable")
                : t("notification_inbox_bell", { count: countValue })
            }
            aria-expanded={opened}
            onClick={() => {
              if (opened) {
                closeInbox();
              } else {
                setOpened(true);
              }
            }}
          >
            <Indicator
              inline
              position="top-end"
              size={16}
              color="var(--bbui-color-error)"
              label={countValue}
              maxValue={99}
              disabled={countValue === 0}
            >
              <BellIcon size={20} />
            </Indicator>
          </ActionIcon>
        </Popover.Target>
        <Popover.Dropdown p="0.5rem">
          <Stack gap="0.25rem">
            <Group justify="space-between" align="center">
              <HeadingText level={5}>
                {t("notification_inbox_title")}
              </HeadingText>
              <Group gap="0.25rem">
                <Button
                  size="compact-xs"
                  variant="ghost"
                  color="primary"
                  disabled={!countValue}
                  loading={markAllRead.isPending}
                  onClick={() => markAllRead.mutate()}
                >
                  {t("notification_inbox_mark_all_read")}
                </Button>
                <Button
                  size="compact-xs"
                  variant="ghost"
                  color="error"
                  disabled={items.length === 0}
                  onClick={() => {
                    closeInbox();
                    setConfirmDelete(true);
                  }}
                >
                  {t("notification_inbox_delete_all")}
                </Button>
              </Group>
            </Group>
            {!connected && (
              <div role="status">
                <BodyText size="xs" tone="muted">
                  {t("notification_inbox_live_unavailable")}
                </BodyText>
              </div>
            )}
            {count.isError && (
              <div role="status">
                <BodyText size="xs" tone="muted">
                  {t("notification_inbox_count_unavailable")}
                </BodyText>
              </div>
            )}
            <div className={classes.list}>
              {inbox.isPending ? (
                <Skeleton height={80} />
              ) : inbox.isError ? (
                <BodyText size="sm" tone="muted">
                  {t("notification_load_error")}
                </BodyText>
              ) : items.length === 0 ? (
                <BodyText size="sm" tone="muted">
                  {t("notification_inbox_empty")}
                </BodyText>
              ) : (
                items.map((item) => (
                  <NotificationInboxItem
                    key={item.id}
                    item={item}
                    onMarkRead={markNotificationRead}
                    onDelete={(id) => remove.mutate(id)}
                  />
                ))
              )}
              {inbox.hasNextPage && (
                <Button
                  fullWidth
                  size="compact-sm"
                  variant="ghost"
                  color="primary"
                  loading={inbox.isFetchingNextPage}
                  onClick={() => void inbox.fetchNextPage()}
                >
                  {t("notification_inbox_load_more")}
                </Button>
              )}
            </div>
          </Stack>
        </Popover.Dropdown>
      </Popover>
      <Modal
        opened={confirmDelete}
        onClose={() => setConfirmDelete(false)}
        title={t("notification_inbox_delete_all")}
      >
        <Stack>
          <BodyText size="sm" tone="secondary">
            {t("notification_inbox_delete_all_confirm")}
          </BodyText>
          <ModalActions
            actionColor="error"
            actionLabel={t("delete")}
            isPending={removeAll.isPending}
            onCancel={() => setConfirmDelete(false)}
            onAction={() =>
              removeAll.mutate(undefined, {
                onSuccess: () => setConfirmDelete(false),
              })
            }
          />
        </Stack>
      </Modal>
    </>
  );
};

export default NotificationInbox;
