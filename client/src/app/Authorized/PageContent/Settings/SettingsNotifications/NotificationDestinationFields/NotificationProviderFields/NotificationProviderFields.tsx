import { Stack } from "@mantine/core";
import type { UseFormReturnType } from "@mantine/form";
import {
  Checkbox,
  CollapsibleCard,
  PasswordInput,
  Select,
  Textarea,
  TextInput,
} from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import type { INotificationDestinationFormValues } from "~/helpers/notificationDestinationForm";
import type { NotificationDestinationProvider } from "~/models/notificationDestination";

interface NotificationProviderFieldsProps {
  provider: NotificationDestinationProvider;
  form: UseFormReturnType<INotificationDestinationFormValues>;
  isNew: boolean;
  hasStoredToken: boolean;
  advancedExpanded: boolean;
  onAdvancedExpandedChange: (expanded: boolean) => void;
}

const NotificationProviderFields = ({
  provider,
  form,
  isNew,
  hasStoredToken,
  advancedExpanded,
  onAdvancedExpandedChange,
}: NotificationProviderFieldsProps): React.ReactNode => {
  const { t } = useTranslation();
  const keepCurrentDescription = isNew
    ? undefined
    : t("notification_leave_unchanged");

  switch (provider) {
    case "webhook":
      return (
        <>
          <PasswordInput
            autoComplete="new-password"
            label={t("notification_webhook_url")}
            description={keepCurrentDescription}
            {...form.getInputProps("webhookUrl")}
          />
          <CollapsibleCard
            title={t("notification_advanced")}
            expanded={advancedExpanded}
            onExpandedChange={onAdvancedExpandedChange}
          >
            <Stack gap="0.5rem">
              <Textarea
                label={t("notification_headers")}
                description={t("notification_headers_help")}
                autosize
                minRows={2}
                {...form.getInputProps("headers")}
              />
              <Select
                label={t("notification_content_type")}
                data={["application/json", "text/plain"]}
                allowDeselect={false}
                {...form.getInputProps("contentType")}
              />
              <Textarea
                label={t("notification_body_template")}
                description={t("notification_body_template_help")}
                autosize
                minRows={3}
                {...form.getInputProps("bodyTemplate")}
              />
            </Stack>
          </CollapsibleCard>
        </>
      );
    case "ntfy":
      return (
        <>
          <TextInput
            label={t("notification_ntfy_server_url")}
            {...form.getInputProps("ntfyServerUrl")}
          />
          <TextInput
            label={t("notification_ntfy_topic")}
            {...form.getInputProps("ntfyTopic")}
          />
          <PasswordInput
            autoComplete="new-password"
            label={t("notification_ntfy_access_token")}
            description={
              hasStoredToken ? t("notification_leave_unchanged") : undefined
            }
            disabled={form.values.removeNtfyAccessToken}
            {...form.getInputProps("ntfyAccessToken")}
          />
          {hasStoredToken && (
            <Checkbox
              label={t("notification_ntfy_remove_access_token")}
              {...form.getInputProps("removeNtfyAccessToken", {
                type: "checkbox",
              })}
            />
          )}
        </>
      );
    case "discord":
      return (
        <PasswordInput
          autoComplete="new-password"
          label={t("notification_discord_webhook_url")}
          description={keepCurrentDescription}
          {...form.getInputProps("discordWebhookUrl")}
        />
      );
  }
};

export default NotificationProviderFields;
