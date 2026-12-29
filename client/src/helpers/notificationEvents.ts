import type { NotificationEventType } from "~/models/notificationEvent";

export interface INotificationEventGroup {
  labelKey: string;
  eventTypes: NotificationEventType[];
}

const eventGroups: (INotificationEventGroup & { superuserOnly?: boolean })[] = [
  {
    labelKey: "notification_group_transactions",
    eventTypes: [
      "transactions_added",
      "transactions_need_categorization",
      "large_transactions_added",
      "recurring_reminder",
    ],
  },
  {
    labelKey: "notification_group_budgets_and_goals",
    eventTypes: ["budget_warning", "goal_reached"],
  },
  {
    labelKey: "notification_group_problems",
    eventTypes: ["sync_failed", "import_failed"],
  },
  {
    // The server only sends these events to superusers.
    labelKey: "notification_group_server",
    eventTypes: ["backup_failed", "app_update_available"],
    superuserOnly: true,
  },
];

export const getVisibleEventGroups = (
  isSuperuser: boolean,
): INotificationEventGroup[] =>
  eventGroups.filter((group) => isSuperuser || !group.superuserOnly);

/** Counts the selected events that the user can receive. */
export const countVisibleEvents = (
  eventTypes: readonly string[],
  isSuperuser: boolean,
): number =>
  getVisibleEventGroups(isSuperuser)
    .flatMap((group) => group.eventTypes)
    .filter((type) => eventTypes.includes(type)).length;
