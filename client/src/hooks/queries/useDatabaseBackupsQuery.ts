import { useQuery } from "@tanstack/react-query";
import { databaseBackupsQueryKey } from "~/helpers/requests";
import type { IDatabaseBackupsResponse } from "~/models/databaseBackup";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useDatabaseBackupsQuery = (enabled: boolean) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [databaseBackupsQueryKey],
    enabled,
    queryFn: async (): Promise<IDatabaseBackupsResponse> => {
      const response = await request({
        url: "/api/admin/database-backups",
        method: "GET",
      });
      return response.data as IDatabaseBackupsResponse;
    },
    refetchInterval: (query) =>
      query.state.data?.hasActiveOperation ? 2000 : false,
  });
};
