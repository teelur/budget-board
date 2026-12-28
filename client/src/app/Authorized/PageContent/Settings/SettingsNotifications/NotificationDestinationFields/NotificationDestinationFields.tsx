import { Stack } from "@mantine/core";
import { isNotEmpty, useField } from "@mantine/form";
import {
  Button,
  Checkbox,
  Modal,
  MultiSelect,
  Select,
  TextInput,
} from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { getVisibleEventTypes } from "~/helpers/notificationEvents";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { useNotificationDestinationMutations } from "~/hooks/mutations/useNotificationDestinationMutations";
import { useApplicationUserQuery } from "~/hooks/queries/useApplicationUserQuery";
import type {
  INotificationDestinationDetailsResponse,
  INotificationDestinationRequest,
  NotificationDestinationProvider,
} from "~/models/notificationDestination";
import { notificationSecretMask } from "~/models/notificationDestination";
import NotificationProviderFields from "./NotificationProviderFields/NotificationProviderFields";

interface NotificationDestinationFieldsProps {
  destination?: INotificationDestinationDetailsResponse;
  onClose: () => void;
}

const NotificationDestinationFields = ({
  destination,
  onClose,
}: NotificationDestinationFieldsProps): React.ReactNode => {
  const { t } = useTranslation();
  const { save } = useNotificationDestinationMutations();
  const applicationUser = useApplicationUserQuery();
  const visibleEventTypes = getVisibleEventTypes(
    applicationUser.data?.isSuperuser === true,
  );
  const provider = useField<NotificationDestinationProvider>({
    initialValue: destination?.provider ?? "webhook",
  });
  const name = useField<string>({
    initialValue: destination?.name ?? "",
    validate: isNotEmpty(t("notification_name_required")),
  });
  const webhookDestination =
    destination?.provider === "webhook" ? destination : undefined;
  const ntfyDestination =
    destination?.provider === "ntfy" ? destination : undefined;
  const discordDestination =
    destination?.provider === "discord" ? destination : undefined;
  const url = useField<string>({
    initialValue: webhookDestination?.url ?? "",
    validate: isNotEmpty(t("notification_url_required")),
  });
  const headers = useField<string>({
    initialValue: webhookDestination
      ? JSON.stringify(
          Object.fromEntries(
            Object.keys(webhookDestination.headers).map((key) => [
              key,
              notificationSecretMask,
            ]),
          ),
          null,
          2,
        )
      : "",
  });
  const contentType = useField<string>({
    initialValue: webhookDestination?.contentType ?? "application/json",
  });
  const body = useField<string>({
    initialValue:
      webhookDestination?.bodyTemplate ??
      '{"content":"{{message}}","details":"{{financial_details}}","transactions":{{transaction_details}}}',
  });
  const ntfyServerUrl = useField<string>({
    initialValue: ntfyDestination?.ntfyServerUrl ?? "https://ntfy.sh",
    validate: isNotEmpty(t("notification_ntfy_server_url_required")),
  });
  const ntfyTopic = useField<string>({
    initialValue: ntfyDestination?.ntfyTopic ?? "",
    validate: isNotEmpty(t("notification_ntfy_topic_required")),
  });
  const ntfyAccessToken = useField<string>({
    initialValue: ntfyDestination?.ntfyAccessToken ?? "",
  });
  const discordWebhookUrl = useField<string>({
    initialValue: discordDestination?.discordWebhookUrl ?? "",
    validate: isNotEmpty(t("notification_discord_webhook_url_required")),
  });
  const events = useField<string[]>({
    initialValue: destination?.eventTypes ?? [],
  });
  const includeDetails = useField<boolean>({
    initialValue: destination?.includeFinancialDetails ?? false,
  });

  const saveDestination = (data: INotificationDestinationRequest) => {
    save.mutate({ id: destination?.id, data }, { onSuccess: onClose });
  };

  const handleSave = async () => {
    if (await name.validate()) {
      return;
    }

    const common = {
      name: name.getValue().trim(),
      eventTypes: events.getValue(),
      includeFinancialDetails: includeDetails.getValue(),
    };

    switch (provider.getValue()) {
      case "webhook": {
        if (await url.validate()) {
          return;
        }

        let parsedHeaders: Record<string, string> | undefined;
        if (headers.getValue().trim()) {
          try {
            const parsed: unknown = JSON.parse(headers.getValue());
            if (
              !parsed ||
              typeof parsed !== "object" ||
              Array.isArray(parsed) ||
              Object.values(parsed).some((value) => typeof value !== "string")
            ) {
              throw new Error("Invalid headers");
            }
            parsedHeaders = Object.fromEntries(
              Object.entries(parsed).map(([key, value]) => [
                key,
                String(value),
              ]),
            );
          } catch {
            showNotification({
              type: NotificationType.Error,
              message: t("notification_headers_invalid"),
            });
            return;
          }
        }

        const bodyTemplate = body.getValue().trim();
        saveDestination({
          ...common,
          provider: "webhook",
          url: url.getValue().trim(),
          headers: parsedHeaders,
          contentType: contentType.getValue(),
          ...(bodyTemplate ? { bodyTemplate } : {}),
        });
        return;
      }
      case "ntfy":
        if ((await ntfyServerUrl.validate()) || (await ntfyTopic.validate())) {
          return;
        }
        saveDestination({
          ...common,
          provider: "ntfy",
          ntfyServerUrl: ntfyServerUrl.getValue().trim(),
          ntfyTopic: ntfyTopic.getValue().trim(),
          ntfyAccessToken: ntfyAccessToken.getValue(),
        });
        return;
      case "discord":
        if (await discordWebhookUrl.validate()) {
          return;
        }
        saveDestination({
          ...common,
          provider: "discord",
          discordWebhookUrl: discordWebhookUrl.getValue().trim(),
        });
    }
  };

  return (
    <Modal
      opened
      onClose={onClose}
      title={t(
        destination
          ? "notification_edit_destination"
          : "notification_add_destination",
      )}
    >
      <Stack gap="0.5rem">
        <TextInput label={t("name")} {...name.getInputProps()} />
        <Select
          label={t("notification_provider")}
          data={[
            { value: "webhook", label: t("notification_provider_webhook") },
            { value: "ntfy", label: t("notification_provider_ntfy") },
            { value: "discord", label: t("notification_provider_discord") },
          ]}
          disabled={Boolean(destination)}
          {...provider.getInputProps()}
        />
        <NotificationProviderFields
          provider={provider.getValue()}
          url={url}
          headers={headers}
          contentType={contentType}
          body={body}
          ntfyServerUrl={ntfyServerUrl}
          ntfyTopic={ntfyTopic}
          ntfyAccessToken={ntfyAccessToken}
          discordWebhookUrl={discordWebhookUrl}
        />
        <MultiSelect
          label={t("notification_events")}
          data={visibleEventTypes.map((type) => ({
            value: type,
            label: t(`notification_${type}`),
          }))}
          {...events.getInputProps()}
          // Hidden event types stay selected so saving does not drop them.
          value={events
            .getValue()
            .filter((value) =>
              visibleEventTypes.some((type) => type === value),
            )}
          onChange={(values: string[]) =>
            events.setValue([
              ...values,
              ...events
                .getValue()
                .filter(
                  (value) => !visibleEventTypes.some((type) => type === value),
                ),
            ])
          }
        />
        <Checkbox
          label={t("notification_include_financial_details")}
          checked={includeDetails.getValue()}
          onChange={(event) =>
            includeDetails.setValue(event.currentTarget.checked)
          }
        />
        <Button
          variant="filled"
          color="primary"
          size="compact-sm"
          onClick={handleSave}
          loading={save.isPending}
        >
          {t("save")}
        </Button>
      </Stack>
    </Modal>
  );
};

export default NotificationDestinationFields;
