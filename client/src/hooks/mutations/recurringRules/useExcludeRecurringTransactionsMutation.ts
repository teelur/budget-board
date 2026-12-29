import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import {
  invalidateRecurringQueries,
  translateAxiosError,
} from "~/helpers/requests";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

interface ExcludeRecurringTransactionsInput {
  recurringRuleID: string;
  transactionIDs: string[];
}

export const useExcludeRecurringTransactionsMutation = () => {
  const queryClient = useQueryClient();
  const { request } = useAuth();

  return useMutation({
    mutationFn: async ({
      recurringRuleID,
      transactionIDs,
    }: ExcludeRecurringTransactionsInput) =>
      await request({
        url: `/api/recurringRule/${recurringRuleID}/exclusions`,
        method: "POST",
        data: transactionIDs,
      }),
    onSuccess: async () => {
      await invalidateRecurringQueries(queryClient);
    },
    onError: (error: AxiosError) => {
      showNotification({
        message: translateAxiosError(error),
        type: NotificationType.Error,
      });
    },
  });
};
