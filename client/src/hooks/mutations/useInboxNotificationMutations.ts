import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { AxiosError } from "axios";
import { NotificationType, showNotification } from "~/helpers/notifications";
import {
  inboxNotificationsQueryKey,
  inboxPreferencesQueryKey,
  translateAxiosError,
} from "~/helpers/requests";
import type { NotificationEventType } from "~/models/notificationEvent";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useInboxNotificationMutations = () => {
  const { request } = useAuth();
  const queryClient = useQueryClient();
  const onError = (error: AxiosError) =>
    showNotification({
      type: NotificationType.Error,
      message: translateAxiosError(error),
    });
  const refresh = async () =>
    await queryClient.invalidateQueries({
      queryKey: [inboxNotificationsQueryKey],
    });

  const markRead = useMutation({
    mutationFn: async (ids: string[]) =>
      await request({
        url: "/api/InboxNotification/read",
        method: "POST",
        data: { ids },
      }),
    onSuccess: refresh,
    onError,
  });
  const markAllRead = useMutation({
    mutationFn: async () =>
      await request({ url: "/api/InboxNotification/read-all", method: "POST" }),
    onSuccess: refresh,
    onError,
  });
  const remove = useMutation({
    mutationFn: async (id: string) =>
      await request({ url: `/api/InboxNotification/${id}`, method: "DELETE" }),
    onSuccess: refresh,
    onError,
  });
  const removeAll = useMutation({
    mutationFn: async () =>
      await request({ url: "/api/InboxNotification", method: "DELETE" }),
    onSuccess: refresh,
    onError,
  });
  const savePreferences = useMutation({
    mutationFn: async (enabledEventTypes: NotificationEventType[]) =>
      await request({
        url: "/api/InboxNotification/preferences",
        method: "PUT",
        data: { enabledEventTypes },
      }),
    onSuccess: async () =>
      await queryClient.invalidateQueries({
        queryKey: [inboxPreferencesQueryKey],
      }),
    onError,
  });
  return { markRead, markAllRead, remove, removeAll, savePreferences };
};
