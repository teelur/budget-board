import type { NotificationEventType } from "./notificationEvent";

export interface IInboxNotificationTransaction {
  date: string;
  merchant: string;
  category: string;
  amount: number;
  displayDate: string;
  displayAmount: string;
}

export interface IInboxNotificationTransactionSummary {
  currency: string;
  decimalPlaces: number;
  items: IInboxNotificationTransaction[];
  omittedCount: number;
}

export interface IInboxNotificationResponse {
  id: string;
  type: NotificationEventType;
  message: string;
  details: string | null;
  transactionSummary: IInboxNotificationTransactionSummary | null;
  createdAt: string;
  readAt: string | null;
  link: string | null;
}

export interface IInboxNotificationPageResponse {
  items: IInboxNotificationResponse[];
  hasMore: boolean;
}

export interface IInboxPreferencesResponse {
  enabledEventTypes: NotificationEventType[];
}

export interface IInboxCursor {
  beforeTime: string;
  beforeId: string;
}
