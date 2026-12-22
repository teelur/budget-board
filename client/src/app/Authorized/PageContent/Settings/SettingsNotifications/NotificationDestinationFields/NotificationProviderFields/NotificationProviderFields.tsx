import type { UseFieldReturnType } from "@mantine/form";
import { Select, Textarea, TextInput } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import type { NotificationDestinationProvider } from "~/models/notificationDestination";

interface NotificationProviderFieldsProps {
  provider: NotificationDestinationProvider;
  url: UseFieldReturnType<string>;
  headers: UseFieldReturnType<string>;
  contentType: UseFieldReturnType<string>;
  body: UseFieldReturnType<string>;
  ntfyServerUrl: UseFieldReturnType<string>;
  ntfyTopic: UseFieldReturnType<string>;
  ntfyAccessToken: UseFieldReturnType<string>;
  discordWebhookUrl: UseFieldReturnType<string>;
}

const NotificationProviderFields = ({
  provider,
  url,
  headers,
  contentType,
  body,
  ntfyServerUrl,
  ntfyTopic,
  ntfyAccessToken,
  discordWebhookUrl,
}: NotificationProviderFieldsProps): React.ReactNode => {
  const { t } = useTranslation();

  switch (provider) {
    case "webhook":
      return (
        <>
          <TextInput
            label={t("notification_webhook_url")}
            {...url.getInputProps()}
          />
          <Textarea
            label={t("notification_headers")}
            description={t("notification_headers_description")}
            {...headers.getInputProps()}
          />
          <Select
            label={t("notification_content_type")}
            data={[
              { value: "application/json", label: "application/json" },
              { value: "text/plain", label: "text/plain" },
            ]}
            {...contentType.getInputProps()}
          />
          <Textarea
            label={t("notification_body_template")}
            description={t("notification_template_description")}
            {...body.getInputProps()}
          />
        </>
      );
    case "ntfy":
      return (
        <>
          <TextInput
            label={t("notification_ntfy_server_url")}
            {...ntfyServerUrl.getInputProps()}
          />
          <TextInput
            label={t("notification_ntfy_topic")}
            {...ntfyTopic.getInputProps()}
          />
          <TextInput
            type="password"
            autoComplete="new-password"
            label={t("notification_ntfy_access_token")}
            description={t("notification_ntfy_access_token_description")}
            {...ntfyAccessToken.getInputProps()}
          />
        </>
      );
    case "discord":
      return (
        <TextInput
          type="password"
          autoComplete="new-password"
          label={t("notification_discord_webhook_url")}
          {...discordWebhookUrl.getInputProps()}
        />
      );
  }
};

export default NotificationProviderFields;
