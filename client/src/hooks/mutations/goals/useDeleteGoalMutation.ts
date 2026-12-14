import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import {
  budgetsQueryKey,
  goalsQueryKey,
  transactionCategoriesQueryKey,
  transactionsQueryKey,
  translateAxiosError,
} from "~/helpers/requests";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useDeleteGoalMutation = () => {
  const queryClient = useQueryClient();
  const { request } = useAuth();

  return useMutation({
    mutationFn: async (goalId: string) =>
      await request({
        url: "/api/goal",
        method: "DELETE",
        params: { goalId },
      }),
    onSuccess: async () => {
      // Goals can create, rename and delete a category, along with its budgets and transactions.
      await Promise.all(
        [
          goalsQueryKey,
          transactionCategoriesQueryKey,
          budgetsQueryKey,
          transactionsQueryKey,
        ].map((queryKey) =>
          queryClient.invalidateQueries({ queryKey: [queryKey] }),
        ),
      );
    },
    onError: (error: AxiosError) => {
      showNotification({
        type: NotificationType.Error,
        message: translateAxiosError(error),
      });
    },
  });
};
