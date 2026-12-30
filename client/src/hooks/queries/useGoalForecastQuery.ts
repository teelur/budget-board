import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { AxiosResponse } from "axios";
import { goalsQueryKey } from "~/helpers/requests";
import { IGoalForecastResponse } from "~/models/goal";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

interface UseGoalForecastQueryProps {
  goalId: string;
  monthlyContribution: number;
  enabled: boolean;
}

/** Forecasts a goal for a monthly contribution that has not been saved. */
export const useGoalForecastQuery = ({
  goalId,
  monthlyContribution,
  enabled,
}: UseGoalForecastQueryProps) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [goalsQueryKey, "forecast", goalId, monthlyContribution],
    queryFn: async (): Promise<IGoalForecastResponse | null> => {
      const res: AxiosResponse = await request({
        url: "/api/goal/forecast",
        method: "GET",
        params: { goalId, monthlyContribution },
      });

      return res.data as IGoalForecastResponse | null;
    },
    placeholderData: keepPreviousData,
    enabled,
  });
};
