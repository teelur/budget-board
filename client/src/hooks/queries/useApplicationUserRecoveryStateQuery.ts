import { useQuery } from "@tanstack/react-query";
import { AxiosResponse } from "axios";
import { applicationUserRecoveryStateQueryKey } from "~/helpers/requests";
import { IApplicationUserRecoveryStateResponse } from "~/models/applicationUser";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useApplicationUserRecoveryStateQuery = (enabled: boolean) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [applicationUserRecoveryStateQueryKey],
    queryFn: async (): Promise<IApplicationUserRecoveryStateResponse> => {
      const res: AxiosResponse = await request({
        url: "/api/applicationUser/recovery-state",
        method: "GET",
      });

      return res.data as IApplicationUserRecoveryStateResponse;
    },
    enabled,
  });
};
