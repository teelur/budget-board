import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import {
  accountsQueryKey,
  balancesQueryKey,
  budgetsQueryKey,
  goalsQueryKey,
  invalidateRecurringQueries,
  transactionsQueryKey,
  translateAxiosError,
} from "~/helpers/requests";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useRunAutomaticTransactionCategorizerMutation = () => {
  const queryClient = useQueryClient();
  const { request } = useAuth();

  return useMutation({
    mutationFn: async () =>
      await request({
        url: "/api/automaticTransactionCategorizer/run",
        method: "POST",
      }),
    onSuccess: async (data) => {
      await queryClient.invalidateQueries({
        queryKey: [transactionsQueryKey],
      });
      await invalidateRecurringQueries(queryClient);
      await queryClient.invalidateQueries({
        queryKey: [accountsQueryKey],
      });
      await queryClient.invalidateQueries({
        queryKey: [balancesQueryKey],
      });
      await queryClient.invalidateQueries({ queryKey: [goalsQueryKey] });
      await queryClient.invalidateQueries({ queryKey: [budgetsQueryKey] });

      showNotification({
        message: data?.data,
        type: NotificationType.Success,
      });
    },
    onError: (error: AxiosError) => {
      showNotification({
        message: translateAxiosError(error),
        type: NotificationType.Error,
      });
    },
  });
};
