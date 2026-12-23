import { useQuery } from "@tanstack/react-query";
import { inboxPreferencesQueryKey } from "~/helpers/requests";
import type { IInboxPreferencesResponse } from "~/models/inboxNotification";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useInboxPreferencesQuery = () => {
  const { request } = useAuth();
  return useQuery({
    queryKey: [inboxPreferencesQueryKey],
    gcTime: 0,
    meta: { skipGlobalErrorToast: true },
    queryFn: async ({ signal }): Promise<IInboxPreferencesResponse> =>
      (
        await request({
          url: "/api/InboxNotification/preferences",
          method: "GET",
          signal,
        })
      ).data,
  });
};
