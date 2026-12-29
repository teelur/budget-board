import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import {
  invalidateRecurringQueries,
  translateAxiosError,
} from "~/helpers/requests";
import { IRecurringRuleUpdateRequest } from "~/models/recurringRule";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useUpdateRecurringRuleMutation = () => {
  const queryClient = useQueryClient();
  const { request } = useAuth();

  return useMutation({
    mutationFn: async (data: IRecurringRuleUpdateRequest) =>
      await request({
        url: "/api/recurringRule",
        method: "PUT",
        data,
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
