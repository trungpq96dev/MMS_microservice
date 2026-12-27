export interface AuditLog {
  id: number;
  userId: number | null;
  userName: string | null;
  action: string;
  entityType: string;
  entityId: string | null;
  oldValue: string | null;
  newValue: string | null;
  deviceId: string | null;
  ipAddress: string | null;
  description: string | null;
  correlationId: string | null;
  createdAt: string;
}

export interface AuditLogFilter {
  entityType?: string | null;
  entityId?: string | null;
  action?: string | null;
  userId?: number | null;
  fromUtc?: string | null;
  toUtc?: string | null;
}

/** Display labels for audit log actions. */
export const AuditActionLabels: Record<string, string> = {
  Login: 'Sign In',
  LoginFailed: 'Sign-In Failed',
  Logout: 'Sign Out',
  TokenRefresh: 'Token Refresh',
  Create: 'Create',
  Update: 'Update',
  Delete: 'Delete',
  Activate: 'Activate',
  Deactivate: 'Deactivate',
};

export const AuditEntityLabels: Record<string, string> = {
  User: 'User',
  Material: 'Material',
  Department: 'Department',
  Warehouse: 'Warehouse',
  WarehouseBin: 'Warehouse Bin',
  Supplier: 'Supplier',
};
