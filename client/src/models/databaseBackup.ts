export type DatabaseBackupFrequency = "daily" | "weekly";

export interface IDatabaseBackupSettingsResponse {
  scheduleEnabled: boolean;
  frequency: DatabaseBackupFrequency;
  dayOfWeek: string | null;
  scheduledTime: string;
  retentionCount: number;
  nextScheduledAt: string | null;
}

export interface IDatabaseBackupSettingsRequest {
  scheduleEnabled: boolean;
  frequency: DatabaseBackupFrequency;
  dayOfWeek: string | null;
  scheduledTime: string;
  retentionCount: number;
}

export interface IDatabaseBackupRunResponse {
  id: string;
  targetBackupId: string | null;
  operation: "backup" | "restore";
  trigger: "manual" | "scheduled" | "pre_restore" | "restore";
  status:
    | "queued"
    | "running"
    | "completed"
    | "completed_with_retention_warning"
    | "deleted"
    | "failed"
    | "expired"
    | "recovery_required";
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  sizeBytes: number | null;
  failureCode: string | null;
  failureMessage: string | null;
  canRestore: boolean;
  isSchemaOlder: boolean;
}

export interface IDatabaseBackupsResponse {
  settings: IDatabaseBackupSettingsResponse;
  storageAvailable: boolean;
  storageErrorCode: string | null;
  freeSpaceBytes: number | null;
  hasActiveOperation: boolean;
  maintenanceMode: boolean;
  runs: IDatabaseBackupRunResponse[];
}

export interface IDatabaseBackupOperationResponse {
  id: string;
  status: string;
}
