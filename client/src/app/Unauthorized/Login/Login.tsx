import { Group, Stack } from "@mantine/core";
import {
  Alert,
  Button,
  Card,
  Checkbox,
  PasswordInput,
  TextInput,
} from "@teelur/budget-board-ui";
import { Info } from "lucide-react";
import { hasLength, useField } from "@mantine/form";
import React from "react";
import { LoginCardState } from "../Welcome";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";
import { useQueryClient } from "@tanstack/react-query";
import { AxiosError } from "axios";
import { translateAxiosError } from "~/helpers/requests";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { getProjectEnvVariables } from "~/shared/projectEnvVariables";
import { useTranslation } from "react-i18next";
import { OidcAuthFlows } from "~/models/oidc";
import { useLoginMutation } from "~/hooks/mutations/auth/useLoginMutation";
import { useResendConfirmationEmailMutation } from "~/hooks/mutations/auth/useResendConfirmationEmailMutation";

interface LoginProps {
  setLoginCardState: React.Dispatch<React.SetStateAction<LoginCardState>>;
  setUserName: React.Dispatch<React.SetStateAction<string>>;
  setUserPassword: React.Dispatch<React.SetStateAction<string>>;
  rememberMe: boolean;
  setRememberMe: React.Dispatch<React.SetStateAction<boolean>>;
}

const Login = (props: LoginProps): React.ReactNode => {
  const { t } = useTranslation();
  const {
    setIsUserAuthenticated,
    startOidcLogin,
    oidcLoading,
    emailRecoveryEnabled,
  } = useAuth();
  const queryClient = useQueryClient();
  const loginMutation = useLoginMutation();
  const resendConfirmationEmailMutation = useResendConfirmationEmailMutation();

  const { envVariables } = getProjectEnvVariables();

  const isDemoMode = envVariables.VITE_DEMO_MODE?.toLowerCase() === "true";
  const isLocalAuthEnabled =
    envVariables.VITE_DISABLE_LOCAL_AUTH?.toLowerCase() !== "true";
  const isOidcEnabled =
    envVariables.VITE_OIDC_ENABLED?.toLowerCase() === "true";

  const usernameField = useField<string>({
    initialValue: isDemoMode ? "demo@example.com" : "",
    validate: hasLength({ min: 1 }, t("username_required_message")),
  });

  const passwordMinLength = 3;
  const passwordField = useField<string>({
    initialValue: isDemoMode ? "demo" : "",
    validate: hasLength(
      { min: passwordMinLength },
      t("password_min_length_message", {
        minLength: passwordMinLength,
      }),
    ),
  });

  const doLogin = (): void => {
    usernameField.validate();
    passwordField.validate();

    if (usernameField.error || passwordField.error) {
      return;
    }

    const username = usernameField.getValue();
    const password = passwordField.getValue();

    loginMutation.mutate(
      {
        username,
        password,
        rememberMe: props.rememberMe,
      },
      {
        onSuccess: (response) => {
          if (response.data === "RequiresTwoFactor") {
            props.setLoginCardState(LoginCardState.LoginWith2fa);
            props.setUserName(username);
            props.setUserPassword(password);
            return;
          }

          setIsUserAuthenticated(true);
        },
        onError: (error) => {
          const axiosError = error as AxiosError;

          if (
            (axiosError.response?.data as any)?.detail ===
            "InvalidUsernameOrPasswordError"
          ) {
            showNotification({
              type: NotificationType.Error,
              message: t("login_failed_message"),
            });
          } else {
            showNotification({
              type: NotificationType.Error,
              message: translateAxiosError(axiosError),
            });
          }
        },
        onSettled: async () => {
          await queryClient.invalidateQueries();
        },
      },
    );
  };

  return (
    <>
      {isDemoMode && (
        <Card.Section p={0} withBorder={false}>
          <Alert
            variant="light"
            color="info"
            icon={<Info size={16} />}
            title={t("demo_mode")}
            w="100%"
          >
            {t("demo_mode_login_hint")}
          </Alert>
        </Card.Section>
      )}
      {isLocalAuthEnabled && (
        <Card.Section p="1rem" withBorder label={t("or")}>
          <Stack
            component="form"
            onSubmit={(event) => {
              event.preventDefault();
              doLogin();
            }}
            w="100%"
            align="center"
            gap="0.75rem"
          >
            <TextInput
              {...usernameField.getInputProps()}
              label={t("username")}
              w="100%"
            />
            <PasswordInput
              {...passwordField.getInputProps()}
              label={t("password")}
              w="100%"
            />
            <Button
              variant="filled"
              color="primary"
              size="compact-md"
              fullWidth
              loading={loginMutation.isPending}
              type="submit"
            >
              {t("login")}
            </Button>
            {emailRecoveryEnabled && (
              <Group gap="0.25rem" w="100%">
                <Button
                  variant="ghost"
                  color="primary"
                  size="compact-sm"
                  type="button"
                  flex="1"
                  onClick={() =>
                    props.setLoginCardState(LoginCardState.RequestPasswordReset)
                  }
                >
                  {t("reset_password")}
                </Button>
                <Button
                  variant="ghost"
                  color="primary"
                  size="compact-sm"
                  loading={resendConfirmationEmailMutation.isPending}
                  type="button"
                  flex="1"
                  onClick={() => {
                    usernameField.validate();
                    const username = usernameField.getValue().trim();
                    if (!username || usernameField.error) {
                      return;
                    }

                    resendConfirmationEmailMutation.mutate(username);
                  }}
                >
                  {t("resend_confirmation_email")}
                </Button>
              </Group>
            )}
          </Stack>
        </Card.Section>
      )}
      {isOidcEnabled && (
        <Card.Section p="1rem">
          <Button
            variant="filled"
            color="secondary"
            size="compact-md"
            fullWidth
            loading={oidcLoading}
            onClick={() =>
              startOidcLogin &&
              startOidcLogin(props.rememberMe, OidcAuthFlows.SignIn)
            }
          >
            {t("login_with_oidc")}
          </Button>
        </Card.Section>
      )}
      <Card.Section p="1rem">
        <Checkbox
          label={t("remember_device")}
          checked={props.rememberMe}
          onChange={(event) => props.setRememberMe(event.currentTarget.checked)}
        />
      </Card.Section>
    </>
  );
};

export default Login;
