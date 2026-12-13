import { useQuery } from "@tanstack/react-query";
import { databaseBackupsQueryKey } from "~/helpers/requests";
import type { IDatabaseBackupsResponse } from "~/models/databaseBackup";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useDatabaseBackupsQuery = (enabled: boolean) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [databaseBackupsQueryKey],
    enabled,
    queryFn: async ({ signal }): Promise<IDatabaseBackupsResponse> => {
      const response = await request({
        url: "/api/admin/database-backups",
        method: "GET",
        signal,
        timeout: 10_000,
      });
      return response.data as IDatabaseBackupsResponse;
    },
    retry: false,
    refetchInterval: (query) =>
      query.state.status !== "error" && query.state.data?.hasActiveOperation
        ? 2000
        : false,
  });
};
