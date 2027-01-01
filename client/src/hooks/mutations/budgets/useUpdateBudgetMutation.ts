import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import { budgetsQueryKey, translateAxiosError } from "~/helpers/requests";
import { IBudgetUpdateRequest } from "~/models/budget";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useUpdateBudgetMutation = () => {
  const queryClient = useQueryClient();
  const { request } = useAuth();

  return useMutation({
    // Leaving the limit input saves it, so a click on another control can send two updates at once.
    // Run them in order so the later one wins.
    scope: { id: budgetsQueryKey },
    mutationFn: async (newBudget: IBudgetUpdateRequest) =>
      await request({
        url: "/api/budget",
        method: "PUT",
        data: newBudget,
      }),
    onSuccess: async () => {
      queryClient.invalidateQueries({ queryKey: [budgetsQueryKey] });
    },
    onError: (error: AxiosError) =>
      showNotification({
        type: NotificationType.Error,
        message: translateAxiosError(error),
      }),
  });
};
