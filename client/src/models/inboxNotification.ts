export const inboxEventTypes = [
  "sync_failed",
  "import_failed",
  "goal_reached",
  "budget_warning",
  "transactions_added",
  "transactions_need_categorization",
  "large_transactions_added",
  "recurring_reminder",
  "backup_failed",
] as const;

export type InboxEventType = (typeof inboxEventTypes)[number];

export interface IInboxNotificationResponse {
  id: string;
  type: InboxEventType;
  message: string;
  details: string | null;
  createdAt: string;
  readAt: string | null;
}

export interface IInboxNotificationPageResponse {
  items: IInboxNotificationResponse[];
  hasMore: boolean;
}

export interface IInboxPreferencesResponse {
  enabledEventTypes: InboxEventType[];
}

export interface IInboxCursor {
  beforeTime: string;
  beforeId: string;
}
