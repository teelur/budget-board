import type { NotificationEventType } from "./notificationEvent";

export interface IInboxNotificationResponse {
  id: string;
  type: NotificationEventType;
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
  enabledEventTypes: NotificationEventType[];
}

export interface IInboxCursor {
  beforeTime: string;
  beforeId: string;
}
