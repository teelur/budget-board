import { useMutation } from "@tanstack/react-query";
import { AxiosError } from "axios";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { translateAxiosError } from "~/helpers/requests";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";
import { useTranslation } from "react-i18next";

export const useResendConfirmationEmailMutation = () => {
  const { request } = useAuth();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: async (username: string) =>
      await request({
        url: "/api/resendConfirmationEmail",
        method: "POST",
        data: { username },
      }),
    onSuccess: () =>
      showNotification({
        type: NotificationType.Information,
        message: t("confirmation_email_sent_if_needed"),
      }),
    onError: (error: AxiosError) =>
      showNotification({
        type: NotificationType.Error,
        message: translateAxiosError(error),
      }),
  });
};
