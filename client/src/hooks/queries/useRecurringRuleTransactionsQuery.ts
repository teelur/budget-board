import { useQuery } from "@tanstack/react-query";
import { recurringRuleTransactionsQueryKey } from "~/helpers/requests";
import { IRecurringRuleTransaction } from "~/models/recurringRule";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useRecurringRuleTransactionsQuery = (recurringRuleID: string) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [recurringRuleTransactionsQueryKey, recurringRuleID],
    queryFn: async (): Promise<IRecurringRuleTransaction[]> => {
      const response = await request({
        url: `/api/recurringRule/${recurringRuleID}/transactions`,
        method: "GET",
      });

      return response.data as IRecurringRuleTransaction[];
    },
  });
};
