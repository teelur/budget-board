import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import {
  automaticRulesQueryKey,
  budgetsQueryKey,
  goalsQueryKey,
  invalidateRecurringQueries,
  transactionCategoriesQueryKey,
  transactionsQueryKey,
  translateAxiosError,
} from "~/helpers/requests";
import { ICategoryUpdateRequest } from "~/models/category";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useUpdateTransactionCategoryMutation = () => {
  const queryClient = useQueryClient();
  const { request } = useAuth();

  return useMutation({
    mutationFn: async (updatedTransactionCategory: ICategoryUpdateRequest) =>
      await request({
        url: "/api/transactionCategory",
        method: "PUT",
        data: updatedTransactionCategory,
      }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({
        queryKey: [transactionCategoriesQueryKey],
      });
      await queryClient.invalidateQueries({
        queryKey: [transactionsQueryKey],
      });
      await queryClient.invalidateQueries({
        queryKey: [budgetsQueryKey],
      });
      await queryClient.invalidateQueries({
        queryKey: [automaticRulesQueryKey],
      });
      await queryClient.invalidateQueries({ queryKey: [goalsQueryKey] });
      await invalidateRecurringQueries(queryClient);
    },
    onError: (error: AxiosError) =>
      showNotification({
        type: NotificationType.Error,
        message: translateAxiosError(error),
      }),
  });
};
