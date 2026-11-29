import { Group, Stack } from "@mantine/core";
import { Button, Card, TextInput } from "@teelur/budget-board-ui";
import { isEmail, useField } from "@mantine/form";
import React from "react";
import { useTranslation } from "react-i18next";
import { useForgotPasswordMutation } from "~/hooks/mutations/auth/useForgotPasswordMutation";
import { LoginCardState } from "../Welcome";

interface RequestPasswordResetProps {
  setLoginCardState: React.Dispatch<React.SetStateAction<LoginCardState>>;
  setRecoveryEmail: React.Dispatch<React.SetStateAction<string>>;
}

const RequestPasswordReset = (
  props: RequestPasswordResetProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const forgotPasswordMutation = useForgotPasswordMutation();

  const emailField = useField<string>({
    initialValue: "",
    validate: (value) => {
      const email = value.trim();
      return email === ""
        ? t("reset_password_missing_email_message")
        : isEmail(t("invalid_email_message"))(email);
    },
  });

  const getValidatedEmail = (): string | null => {
    emailField.validate();
    if (emailField.error) {
      return null;
    }

    return emailField.getValue().trim();
  };

  return (
    <Card.Section>
      <Stack
        component="form"
        align="center"
        gap="1rem"
        w="100%"
        onSubmit={(event) => {
          event.preventDefault();
          const email = getValidatedEmail();
          if (!email) {
            return;
          }

          forgotPasswordMutation.mutate(email, {
            onSuccess: () => {
              props.setRecoveryEmail(email);
              props.setLoginCardState(LoginCardState.ResetPassword);
            },
          });
        }}
      >
        <TextInput
          {...emailField.getInputProps()}
          label={t("email_address")}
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
            onClick={() => props.setLoginCardState(LoginCardState.Login)}
          >
            {t("return_to_login")}
          </Button>
          <Button
            variant="filled"
            color="primary"
            size="compact-sm"
            flex="1 1 0"
            loading={forgotPasswordMutation.isPending}
            type="submit"
          >
            {t("reset_password")}
          </Button>
        </Group>
      </Stack>
    </Card.Section>
  );
};

export default RequestPasswordReset;
