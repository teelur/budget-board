import { useQuery } from "@tanstack/react-query";
import { getAppBuildInfo } from "~/helpers/appUpdates";
import { appUpdateQueryKey } from "~/helpers/requests";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useAppUpdateQuery = () => {
  const { request } = useAuth();
  const currentBuild = getAppBuildInfo(import.meta.env.VITE_VERSION);

  return useQuery({
    queryKey: [appUpdateQueryKey, currentBuild?.version ?? "unknown"],
    enabled: currentBuild !== null,
    queryFn: async ({ signal }) => {
      await request({
        url: "/api/app-update/notification",
        method: "POST",
        data: { currentVersion: currentBuild?.version },
        signal,
      });
      return true;
    },
    gcTime: 0,
    retry: false,
    refetchInterval: 60 * 60 * 1000,
    meta: { skipGlobalErrorToast: true },
  });
};
