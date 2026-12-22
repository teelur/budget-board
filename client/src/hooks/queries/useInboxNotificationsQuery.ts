import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { inboxNotificationsQueryKey } from "~/helpers/requests";
import type {
  IInboxCursor,
  IInboxNotificationPageResponse,
} from "~/models/inboxNotification";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useInboxNotificationsQuery = (enabled: boolean) => {
  const { request } = useAuth();
  return useInfiniteQuery({
    queryKey: [inboxNotificationsQueryKey, "list"],
    enabled,
    gcTime: 0,
    meta: { skipGlobalErrorToast: true },
    initialPageParam: null as IInboxCursor | null,
    queryFn: async ({
      pageParam,
      signal,
    }): Promise<IInboxNotificationPageResponse> =>
      (
        await request({
          url: "/api/InboxNotification",
          method: "GET",
          params: pageParam ?? undefined,
          signal,
        })
      ).data,
    getNextPageParam: (lastPage): IInboxCursor | undefined => {
      const last = lastPage.items.at(-1);
      return lastPage.hasMore && last
        ? { beforeTime: last.createdAt, beforeId: last.id }
        : undefined;
    },
  });
};

export const useInboxUnreadCountQuery = () => {
  const { request } = useAuth();
  return useQuery({
    queryKey: [inboxNotificationsQueryKey, "count"],
    gcTime: 0,
    meta: { skipGlobalErrorToast: true },
    queryFn: async ({ signal }): Promise<number> =>
      (
        await request({
          url: "/api/InboxNotification/unread-count",
          method: "GET",
          signal,
        })
      ).data.count,
  });
};
