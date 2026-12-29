import { useQuery } from "@tanstack/react-query";
import { recurringMonthPaymentsQueryKey } from "~/helpers/requests";
import { IRecurringMonthPayment } from "~/models/recurringRule";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useRecurringMonthPaymentsQuery = () => {
  const { request } = useAuth();

  return useQuery({
    queryKey: [recurringMonthPaymentsQueryKey],
    queryFn: async (): Promise<IRecurringMonthPayment[]> => {
      const response = await request({
        url: "/api/recurringRule/payments",
        method: "GET",
      });

      return response.data as IRecurringMonthPayment[];
    },
  });
};
