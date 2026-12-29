import { useQuery } from "@tanstack/react-query";
import { recurringMonthPaymentsQueryKey } from "~/helpers/requests";
import { IRecurringMonthPayment } from "~/models/recurringRule";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

/**
 * Gets the payments due in a month.
 * @param month - Any date in the month. Without it, the current month is used, and payments still
 * open from the month before are included.
 */
export const useRecurringMonthPaymentsQuery = (month?: string) => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [recurringMonthPaymentsQueryKey, month ?? null],
    queryFn: async (): Promise<IRecurringMonthPayment[]> => {
      const response = await request({
        url: "/api/recurringRule/payments",
        method: "GET",
        params: { month },
      });

      return response.data as IRecurringMonthPayment[];
    },
  });
};
