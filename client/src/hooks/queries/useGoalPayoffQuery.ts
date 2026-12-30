import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { AxiosResponse } from "axios";
import { goalsQueryKey } from "~/helpers/requests";
import { IGoalPayoffPlanResponse } from "~/models/goal";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

interface UseGoalPayoffQueryProps {
  goalId: string;
  monthlyPayment: number;
  enabled: boolean;
}

/** Forecasts a goal's payoff plan for a payment that has not been saved. */
export const useGoalPayoffQuery = ({
  goalId,
  monthlyPayment,
  enabled,
}: UseGoalPayoffQueryProps) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [goalsQueryKey, "payoff", goalId, monthlyPayment],
    queryFn: async (): Promise<IGoalPayoffPlanResponse | null> => {
      const res: AxiosResponse = await request({
        url: "/api/goal/payoff",
        method: "GET",
        params: { goalId, monthlyPayment },
      });

      return res.data as IGoalPayoffPlanResponse | null;
    },
    placeholderData: keepPreviousData,
    enabled,
  });
};
