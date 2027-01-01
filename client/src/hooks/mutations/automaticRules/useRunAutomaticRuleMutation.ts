import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import { useTranslation } from "react-i18next";
import {
  accountsQueryKey,
  balancesQueryKey,
  goalsQueryKey,
  invalidateRecurringQueries,
  transactionsQueryKey,
  translateAxiosError,
} from "~/helpers/requests";
import { IAutomaticRuleCreateRequest } from "~/models/automaticRule";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

export const useRunAutomaticRuleMutation = () => {
  const queryClient = useQueryClient();
  const { request } = useAuth();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: async (automaticRule: IAutomaticRuleCreateRequest) =>
      await request({
        url: "/api/automaticRule/run",
        method: "POST",
        data: automaticRule,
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

      showNotification({
        title: t("rule_executed"),
        message: data?.data ?? t("rule_run_successfully"),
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
