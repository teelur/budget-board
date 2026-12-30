import { useQuery } from "@tanstack/react-query";
import { AxiosResponse } from "axios";
import { goalsQueryKey } from "~/helpers/requests";
import { IGoalResponse } from "~/models/goal";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

interface UseGoalsQueryProps {
  enabled?: boolean;
}

export const useGoalsQuery = ({ enabled = true }: UseGoalsQueryProps = {}) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [goalsQueryKey],
    queryFn: async (): Promise<IGoalResponse[]> => {
      const res: AxiosResponse = await request({
        url: "/api/goal",
        method: "GET",
      });

      return res.data as IGoalResponse[];
    },
    enabled,
  });
};
