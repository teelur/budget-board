import { NotificationType, showNotification } from "~/helpers/notifications";
import { useMutation } from "@tanstack/react-query";
import { AxiosError, AxiosResponse } from "axios";
import { translateAxiosError, ValidationError } from "~/helpers/requests";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";
import { useTranslation } from "react-i18next";
import { RegisterResponse } from "~/models/auth";

export type RegisterData = {
  username: string;
  email?: string;
  password: string;
};

export const useRegisterMutation = () => {
  const { request } = useAuth();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: async (registerData: RegisterData) =>
      await request({
        url: "/api/register",
        method: "POST",
        data: {
          username: registerData.username,
          email: registerData.email,
          password: registerData.password,
        },
      }),
    onSuccess: async (res: AxiosResponse) => {
      const registrationResponse = res.data as RegisterResponse;
      const confirmationEmailFailed =
        registrationResponse.emailConfirmationRequired &&
        !registrationResponse.emailConfirmationSent;
      showNotification({
        type: confirmationEmailFailed
          ? NotificationType.Warning
          : NotificationType.Success,
        message: `${t("account_created_message")}${
          confirmationEmailFailed
            ? t("account_created_confirmation_email_failed_message")
            : registrationResponse.emailConfirmationRequired
              ? t("account_created_check_your_email_message")
              : ""
        }`,
      });
    },
    onError: (error: AxiosError) => {
      if (
        error?.response?.data &&
        error.response?.status === 400 &&
        (error.response.data as ValidationError).title ===
          "One or more validation errors occurred."
      ) {
        showNotification({
          title: t("validation_errors_occurred_message"),
          type: NotificationType.Error,
          message: Object.values(
            (error.response.data as ValidationError).errors,
          ).join("\n"),
        });
      } else {
        showNotification({
          type: NotificationType.Error,
          message: translateAxiosError(error),
        });
      }
    },
  });
};
