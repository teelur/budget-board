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

interface OidcUsernameSetupProps {
  provisioningToken: string;
  suggestedRecoveryEmail?: string;
  onComplete: () => void;
  onCancel: () => void;
}

const OidcUsernameSetup = (props: OidcUsernameSetupProps): React.ReactNode => {
  const { t } = useTranslation();
  const provisionMutation = useOidcProvisionMutation();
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
    usernameField.validate();
    recoveryEmailField.validate();
    if (usernameField.error || recoveryEmailField.error) {
      return;
    }

    try {
      const response = await provisionMutation.mutateAsync({
        provisioningToken: props.provisioningToken,
        username: usernameField.getValue().trim(),
        recoveryEmail: recoveryEmailField.getValue().trim() || undefined,
      });

      if (response.data?.success) {
        props.onComplete();
      }
    } catch (error) {
      const axiosError = error as AxiosError<{ detail?: string }>;
      const detail = axiosError.response?.data?.detail;
      const message =
        detail === "UsernameAlreadyTaken"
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
      <AppShellMain>
        <Group w="100%" h="100vh" justify="center">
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
              <TextInput
                {...recoveryEmailField.getInputProps()}
                label={t("email_address_optional")}
                type="email"
                autoComplete="email"
                w="100%"
              />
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
