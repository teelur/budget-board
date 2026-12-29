import { Stack } from "@mantine/core";
import { useForm } from "@mantine/form";
import {
  BodyText,
  Checkbox,
  Modal,
  Select,
  TextInput,
} from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { ModalActions } from "~/components/ModalActions/ModalActions";
import {
  buildDestinationRequest,
  getInitialDestinationFormValues,
  type INotificationDestinationFormValues,
  parseWebhookHeaders,
} from "~/helpers/notificationDestinationForm";
import { countVisibleEvents } from "~/helpers/notificationEvents";
import { useNotificationDestinationMutations } from "~/hooks/mutations/useNotificationDestinationMutations";
import type { INotificationDestinationDetailsResponse } from "~/models/notificationDestination";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import NotificationEventChecklist from "../NotificationEventChecklist/NotificationEventChecklist";
import NotificationProviderFields from "./NotificationProviderFields/NotificationProviderFields";

interface NotificationDestinationFieldsProps {
  destination?: INotificationDestinationDetailsResponse;
  isSuperuser: boolean;
  onClose: () => void;
}

const NotificationDestinationFields = ({
  destination,
  isSuperuser,
  onClose,
}: NotificationDestinationFieldsProps): React.ReactNode => {
  const { t } = useTranslation();
  const { save } = useNotificationDestinationMutations();
  const { largeTransactionThreshold } = useUserSettings();
  const [advancedExpanded, setAdvancedExpanded] = React.useState(false);
  const isNew = destination === undefined;

  const required = (value: string, message: string) =>
    value.trim() ? null : message;

  const form = useForm<INotificationDestinationFormValues>({
    initialValues: getInitialDestinationFormValues(destination),
    validate: {
      name: (value) => required(value, t("notification_name_required")),
      eventTypes: (value) =>
        countVisibleEvents(value, isSuperuser) === 0
          ? t("notification_events_required")
          : null,
      webhookUrl: (value, values) =>
        isNew && values.provider === "webhook"
          ? required(value, t("notification_url_required"))
          : null,
      headers: (value, values) =>
        values.provider === "webhook" && parseWebhookHeaders(value) === null
          ? t("notification_headers_invalid")
          : null,
      ntfyServerUrl: (value, values) =>
        values.provider === "ntfy"
          ? required(value, t("notification_ntfy_server_url_required"))
          : null,
      ntfyTopic: (value, values) =>
        values.provider === "ntfy"
          ? required(value, t("notification_ntfy_topic_required"))
          : null,
      discordWebhookUrl: (value, values) =>
        isNew && values.provider === "discord"
          ? required(value, t("notification_discord_webhook_url_required"))
          : null,
    },
  });
  const { provider, eventTypes } = form.values;

  const handleSave = form.onSubmit(
    (values) => {
      const data = buildDestinationRequest(values);
      if (data) {
        save.mutate({ id: destination?.id, data }, { onSuccess: onClose });
      }
    },
    (errors) => {
      if (errors.headers) {
        setAdvancedExpanded(true);
      }
    },
  );

  return (
    <Modal
      opened
      onClose={onClose}
      title={t(
        isNew
          ? "notification_add_destination"
          : "notification_edit_destination",
      )}
    >
      <Stack gap="0.75rem">
        <Select
          label={t("notification_provider")}
          placeholder={t("notification_provider_placeholder")}
          data={[
            { value: "discord", label: t("notification_provider_discord") },
            { value: "ntfy", label: t("notification_provider_ntfy") },
            { value: "webhook", label: t("notification_provider_webhook") },
          ]}
          allowDeselect={false}
          disabled={!isNew}
          {...form.getInputProps("provider")}
        />
        {provider && (
          <>
            <TextInput label={t("name")} {...form.getInputProps("name")} />
            <NotificationProviderFields
              provider={provider}
              form={form}
              isNew={isNew}
              hasStoredToken={
                destination?.provider === "ntfy" &&
                Boolean(destination.ntfyAccessToken)
              }
              advancedExpanded={advancedExpanded}
              onAdvancedExpandedChange={setAdvancedExpanded}
            />
            <Stack gap="0.5rem">
              <BodyText tone="primary" size="sm">
                {t("notification_destination_events")}
              </BodyText>
              <NotificationEventChecklist
                value={eventTypes}
                isSuperuser={isSuperuser}
                onToggle={(eventType, checked) =>
                  form.setFieldValue(
                    "eventTypes",
                    checked
                      ? [...eventTypes, eventType]
                      : eventTypes.filter((type) => type !== eventType),
                  )
                }
                renderDetails={(eventType) =>
                  eventType === "large_transactions_added" &&
                  largeTransactionThreshold === null &&
                  eventTypes.includes(eventType) ? (
                    <BodyText c="var(--bbui-color-warning)" size="sm">
                      {t("notification_large_transaction_threshold_missing")}
                    </BodyText>
                  ) : null
                }
              />
              {form.errors.eventTypes && (
                <div role="alert">
                  <BodyText c="var(--bbui-color-error)" size="sm">
                    {form.errors.eventTypes}
                  </BodyText>
                </div>
              )}
            </Stack>
            <Checkbox
              label={t("notification_financial_details")}
              description={t("notification_financial_details_description")}
              {...form.getInputProps("includeFinancialDetails", {
                type: "checkbox",
              })}
            />
            <ModalActions
              actionLabel={t("save")}
              isPending={save.isPending}
              onAction={() => handleSave()}
              onCancel={onClose}
            />
          </>
        )}
      </Stack>
    </Modal>
  );
};

export default NotificationDestinationFields;
