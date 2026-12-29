import { useQuery } from "@tanstack/react-query";
import { recurringRuleMatchesQueryKey } from "~/helpers/requests";
import { IRecurringRuleMatch } from "~/models/recurringRule";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

interface UseRecurringRuleMatchesQueryProps {
  recurringRuleID: string;
  enabled?: boolean;
}

export const useRecurringRuleMatchesQuery = ({
  recurringRuleID,
  enabled = true,
}: UseRecurringRuleMatchesQueryProps) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [recurringRuleMatchesQueryKey, recurringRuleID],
    queryFn: async (): Promise<IRecurringRuleMatch[]> => {
      const response = await request({
        url: `/api/recurringRule/${recurringRuleID}/matches`,
        method: "GET",
      });

      return response.data as IRecurringRuleMatch[];
    },
    enabled,
  });
};
