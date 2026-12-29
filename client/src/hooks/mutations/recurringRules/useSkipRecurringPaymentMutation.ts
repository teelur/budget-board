import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import {
  invalidateRecurringQueries,
  translateAxiosError,
} from "~/helpers/requests";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

interface SkipRecurringPaymentInput {
  recurringRuleID: string;
  dueDate: string;
  isSkipped: boolean;
}

export const useSkipRecurringPaymentMutation = () => {
  const queryClient = useQueryClient();
  const { request } = useAuth();

  return useMutation({
    mutationFn: async ({
      recurringRuleID,
      dueDate,
      isSkipped,
    }: SkipRecurringPaymentInput) =>
      await request({
        url: `/api/recurringRule/${recurringRuleID}/skips/${dueDate}`,
        method: isSkipped ? "POST" : "DELETE",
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
