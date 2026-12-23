import { Group, Stack } from "@mantine/core";
import { useField, isEmail } from "@mantine/form";
import {
  AppShell,
  AppShellMain,
  BodyText,
  Button,
  Card,
  HeadingText,
  TextInput,
} from "@teelur/budget-board-ui";
import { AxiosError } from "axios";
import React from "react";
import { useTranslation } from "react-i18next";
import { translateAxiosError } from "~/helpers/requests";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { useOidcProvisionMutation } from "~/hooks/mutations/oidc/useOidcProvisionMutation";
import { useResendConfirmationEmailMutation } from "~/hooks/mutations/auth/useResendConfirmationEmailMutation";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

interface OidcUsernameSetupProps {
  provisioningToken: string;
  suggestedRecoveryEmail?: string;
  onComplete: () => void;
  onCancel: () => void;
}

const OidcUsernameSetup = (props: OidcUsernameSetupProps): React.ReactNode => {
  const { t } = useTranslation();
  const { emailRecoveryEnabled, loading: authLoading } = useAuth();
  const provisionMutation = useOidcProvisionMutation();
  const resendConfirmationEmailMutation = useResendConfirmationEmailMutation();
  const usernameField = useField<string>({
    initialValue: "",
    validate: (value) => {
      const username = value.trim();
      if (!username) {
        return t("username_required_message");
      }
      return username.length > 256 ? t("username_too_long") : null;
    },
  });
  const recoveryEmailField = useField<string>({
    initialValue: props.suggestedRecoveryEmail ?? "",
    validate: (value) =>
      value.trim() === ""
        ? null
        : isEmail(t("invalid_email_message"))(value.trim()),
  });

  const submit = async (): Promise<void> => {
    if (authLoading) {
      return;
    }

    usernameField.validate();
    if (emailRecoveryEnabled) {
      recoveryEmailField.validate();
    }
    if (
      usernameField.error ||
      (emailRecoveryEnabled && recoveryEmailField.error)
    ) {
      return;
    }

    try {
      const response = await provisionMutation.mutateAsync({
        provisioningToken: props.provisioningToken,
        username: usernameField.getValue().trim(),
        recoveryEmail: emailRecoveryEnabled
          ? recoveryEmailField.getValue().trim() || undefined
          : undefined,
      });

      if (response.data?.success) {
        if (emailRecoveryEnabled && response.data.emailConfirmationRequired) {
          resendConfirmationEmailMutation.mutate(
            usernameField.getValue().trim(),
          );
        }
        props.onComplete();
      }
    } catch (error) {
      const axiosError = error as AxiosError<{ detail?: string }>;
      const detail = axiosError.response?.data?.detail;
      const message =
        detail === "InvalidUsername"
          ? t("invalid_username_message")
          : detail === "UsernameAlreadyTaken"
            ? t("username_already_taken")
            : detail === "UsernameTooLong"
              ? t("username_too_long")
              : detail === "RecoveryEmailAlreadyInUse"
                ? t("recovery_email_unavailable_message")
                : translateAxiosError(axiosError);

      showNotification({
        type: NotificationType.Error,
        message,
      });
    }
  };

  return (
    <AppShell>
      <AppShellMain h="100dvh" style={{ overflowY: "auto" }}>
        <Group w="100%" mih="100%" justify="center">
          <Card w="500px" maw="95%">
            <Stack
              component="form"
              align="center"
              gap="1rem"
              w="100%"
              onSubmit={(event) => {
                event.preventDefault();
                void submit();
              }}
            >
              <Stack align="center" gap="0.5rem" w="100%">
                <HeadingText level={5} ta="center">
                  {t("oidc_username_setup_title")}
                </HeadingText>
                <BodyText component="p" tone="secondary" size="sm" ta="center">
                  {t("oidc_username_setup_description")}
                </BodyText>
              </Stack>
              <TextInput
                {...usernameField.getInputProps()}
                label={t("username")}
                autoComplete="username"
                w="100%"
              />
              {emailRecoveryEnabled && (
                <TextInput
                  {...recoveryEmailField.getInputProps()}
                  label={t("email_address_optional")}
                  type="email"
                  autoComplete="email"
                  w="100%"
                />
              )}
              <Group wrap="nowrap" gap="0.5rem" w="100%">
                <Button
                  variant="filled"
                  color="neutral"
                  size="compact-sm"
                  flex="1 1 0"
                  type="button"
                  onClick={props.onCancel}
                >
                  {t("return_to_login")}
                </Button>
                <Button
                  variant="filled"
                  color="primary"
                  size="compact-sm"
                  flex="1 1 0"
                  loading={provisionMutation.isPending}
                  disabled={authLoading}
                  type="submit"
                >
                  {t("register")}
                </Button>
              </Group>
            </Stack>
          </Card>
        </Group>
      </AppShellMain>
    </AppShell>
  );
};

export default OidcUsernameSetup;
