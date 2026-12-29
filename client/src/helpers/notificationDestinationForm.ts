import type {
  INotificationDestinationDetailsResponse,
  INotificationDestinationRequest,
  NotificationDestinationProvider,
} from "~/models/notificationDestination";
import { notificationSecretMask } from "~/models/notificationDestination";

const defaultWebhookBodyTemplate =
  '{"content":"{{message}}","details":"{{financial_details}}","transactions":{{transaction_details}}}';

export interface INotificationDestinationFormValues {
  provider: NotificationDestinationProvider | null;
  name: string;
  eventTypes: string[];
  includeFinancialDetails: boolean;
  webhookUrl: string;
  headers: string;
  contentType: string;
  bodyTemplate: string;
  ntfyServerUrl: string;
  ntfyTopic: string;
  ntfyAccessToken: string;
  removeNtfyAccessToken: boolean;
  discordWebhookUrl: string;
}

/** Stored secrets start blank; a blank secret keeps the stored value. */
export const getInitialDestinationFormValues = (
  destination?: INotificationDestinationDetailsResponse,
): INotificationDestinationFormValues => {
  const webhook = destination?.provider === "webhook" ? destination : undefined;
  const ntfy = destination?.provider === "ntfy" ? destination : undefined;
  const hasHeaders =
    webhook !== undefined && Object.keys(webhook.headers).length > 0;

  return {
    provider: destination?.provider ?? null,
    name: destination?.name ?? "",
    eventTypes: destination?.eventTypes ?? [],
    includeFinancialDetails: destination?.includeFinancialDetails ?? false,
    webhookUrl: "",
    headers: hasHeaders ? JSON.stringify(webhook.headers, null, 2) : "",
    contentType: webhook?.contentType ?? "application/json",
    bodyTemplate: webhook?.bodyTemplate ?? defaultWebhookBodyTemplate,
    ntfyServerUrl: ntfy?.ntfyServerUrl ?? "https://ntfy.sh",
    ntfyTopic: ntfy?.ntfyTopic ?? "",
    ntfyAccessToken: "",
    removeNtfyAccessToken: false,
    discordWebhookUrl: "",
  };
};

/** Parses a JSON object of string values. Returns null if the input is invalid. */
export const parseWebhookHeaders = (
  input: string,
): Record<string, string> | null => {
  if (!input.trim()) {
    return {};
  }
  try {
    const parsed: unknown = JSON.parse(input);
    if (
      !parsed ||
      typeof parsed !== "object" ||
      Array.isArray(parsed) ||
      Object.values(parsed).some((value) => typeof value !== "string")
    ) {
      return null;
    }
    return parsed as Record<string, string>;
  } catch {
    return null;
  }
};

/** Builds the request from validated values. Returns null if they are incomplete. */
export const buildDestinationRequest = (
  values: INotificationDestinationFormValues,
): INotificationDestinationRequest | null => {
  const common = {
    name: values.name.trim(),
    eventTypes: values.eventTypes,
    includeFinancialDetails: values.includeFinancialDetails,
  };

  switch (values.provider) {
    case "webhook": {
      const headers = parseWebhookHeaders(values.headers);
      if (!headers) {
        return null;
      }
      return {
        ...common,
        provider: "webhook",
        url: values.webhookUrl.trim() || notificationSecretMask,
        headers,
        contentType: values.contentType,
        bodyTemplate: values.bodyTemplate.trim() || defaultWebhookBodyTemplate,
      };
    }
    case "ntfy":
      return {
        ...common,
        provider: "ntfy",
        ntfyServerUrl: values.ntfyServerUrl.trim(),
        ntfyTopic: values.ntfyTopic.trim(),
        ntfyAccessToken: values.removeNtfyAccessToken
          ? ""
          : values.ntfyAccessToken.trim() || notificationSecretMask,
      };
    case "discord":
      return {
        ...common,
        provider: "discord",
        discordWebhookUrl:
          values.discordWebhookUrl.trim() || notificationSecretMask,
      };
    case null:
      return null;
  }
};
