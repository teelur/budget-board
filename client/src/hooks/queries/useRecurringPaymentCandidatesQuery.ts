import { useQuery } from "@tanstack/react-query";
import { recurringPaymentCandidatesQueryKey } from "~/helpers/requests";
import { IRecurringRuleTransaction } from "~/models/recurringRule";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

interface UseRecurringPaymentCandidatesQueryProps {
  recurringRuleID: string;
  dueDate: string;
  enabled?: boolean;
}

/** Gets the unlinked transactions that would pay a payment if they were linked. */
export const useRecurringPaymentCandidatesQuery = ({
  recurringRuleID,
  dueDate,
  enabled = true,
}: UseRecurringPaymentCandidatesQueryProps) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [recurringPaymentCandidatesQueryKey, recurringRuleID, dueDate],
    queryFn: async (): Promise<IRecurringRuleTransaction[]> => {
      const response = await request({
        url: `/api/recurringRule/${recurringRuleID}/payments/${dueDate}/candidates`,
        method: "GET",
      });

      return response.data as IRecurringRuleTransaction[];
    },
    enabled,
  });
};
