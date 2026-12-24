export interface ProcoreConnection {
  companyId: string;
  procoreCompanyId?: string;
  clientId?: string;
  hasClientSecret: boolean;
  /** The stored secret can't be opened any more. */
  needsReconnect?: boolean;
  serverKeyMissing?: boolean;
  baseUrl: string;
  tokenUrl: string;
  enabled: boolean;
  autoPushOnSubmit: boolean;
  timesheetSyncEnabled: boolean;
  lastSyncAt?: string;
  lastSyncStatus?: string;
}

export interface ProcoreConnectionInput {
  procoreCompanyId?: string;
  clientId?: string;
  clientSecret?: string;
  baseUrl?: string;
  tokenUrl?: string;
  enabled: boolean;
  autoPushOnSubmit: boolean;
  timesheetSyncEnabled: boolean;
}

export interface ProcoreSyncResult {
  success: boolean;
  status: string;
  message?: string;
  code?: string;
  procoreProjectId?: string;
  workers?: number;
  hours?: number;
}
