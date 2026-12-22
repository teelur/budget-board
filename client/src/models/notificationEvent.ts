export const notificationEventTypes = [
  "sync_failed",
  "import_failed",
  "goal_reached",
  "budget_warning",
  "transactions_added",
  "transactions_need_categorization",
  "large_transactions_added",
  "recurring_reminder",
  "backup_failed",
  "app_update_available",
] as const;

export type NotificationEventType = (typeof notificationEventTypes)[number];
