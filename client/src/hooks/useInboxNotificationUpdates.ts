import { useQueryClient } from "@tanstack/react-query";
import React from "react";
import { inboxNotificationsQueryKey } from "~/helpers/requests";
import { getProjectEnvVariables } from "~/shared/projectEnvVariables";

export const useInboxNotificationUpdates = () => {
  const queryClient = useQueryClient();
  const [connected, setConnected] = React.useState(false);

  React.useEffect(() => {
    const { envVariables } = getProjectEnvVariables();
    const base = import.meta.env.DEV
      ? `http://${envVariables.VITE_BUDGET_BOARD_DOMAIN}`
      : "";
    let source: EventSource | undefined;
    let retryTimer: ReturnType<typeof setTimeout> | undefined;
    let refreshTimer: ReturnType<typeof setInterval> | undefined;
    let retryDelay = 3000;
    let disposed = false;
    const refresh = () => {
      void queryClient.invalidateQueries({
        queryKey: [inboxNotificationsQueryKey],
      });
    };
    const connect = () => {
      if (disposed) {
        return;
      }
      const current = new EventSource(`${base}/api/InboxNotification/stream`, {
        withCredentials: true,
      });
      source = current;
      current.onopen = () => {
        retryDelay = 3000;
        setConnected(true);
        refresh();
      };
      current.onerror = () => {
        current.close();
        if (disposed) {
          return;
        }
        setConnected(false);
        retryTimer = setTimeout(connect, retryDelay);
        retryDelay = Math.min(retryDelay * 2, 30000);
      };
      current.addEventListener("changed", refresh);
    };
    connect();
    window.addEventListener("focus", refresh);
    refreshTimer = setInterval(refresh, 15000);
    return () => {
      disposed = true;
      source?.close();
      if (retryTimer !== undefined) {
        clearTimeout(retryTimer);
      }
      if (refreshTimer !== undefined) {
        clearInterval(refreshTimer);
      }
      window.removeEventListener("focus", refresh);
      queryClient.removeQueries({ queryKey: [inboxNotificationsQueryKey] });
    };
  }, [queryClient]);

  return connected;
};
