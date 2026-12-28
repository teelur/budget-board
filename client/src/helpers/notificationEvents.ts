import {
  notificationEventTypes,
  type NotificationEventType,
} from "~/models/notificationEvent";

const superuserEventTypes: readonly string[] = [
  "app_update_available",
] satisfies NotificationEventType[];

export const getVisibleEventTypes = (
  isSuperuser: boolean,
): NotificationEventType[] =>
  notificationEventTypes.filter(
    (type) => isSuperuser || !superuserEventTypes.includes(type),
  );
