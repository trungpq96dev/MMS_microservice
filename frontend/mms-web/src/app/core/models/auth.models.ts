export interface LoginRequest {
  userName: string;
  password: string;
}

export interface CurrentUser {
  id: number;
  userName: string;
  fullName: string;
  email: string;
  departmentId: number | null;
  departmentName: string | null;
  roles: string[];
  mustChangePassword: boolean;
  phoneNumber?: string | null;
  jobTitle?: string | null;
  permissions?: string[];
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: CurrentUser;
}

/** Role codes matching dbo.Roles.Code in the backend (10 standard factory roles). */
export const RoleCodes = {
  Admin: 'Admin',
  Requester: 'Requester',
  Leader: 'Leader',
  Gps: 'GPS',
  WarehouseManager: 'WarehouseManager',
  WarehouseStaff: 'WarehouseStaff',
  Buyer: 'Buyer',
  Accounting: 'Accounting',
  Pm: 'PM',
  Viewer: 'Viewer',
} as const;

export type RoleCode = (typeof RoleCodes)[keyof typeof RoleCodes];

/** Display labels for each role. */
export const RoleLabels: Record<string, string> = {
  Admin: 'System Administrator',
  Requester: 'Requester',
  Leader: 'Department Leader',
  GPS: 'GPS Warehouse',
  WarehouseManager: 'Warehouse Manager',
  WarehouseStaff: 'Warehouse Staff',
  Buyer: 'Buyer',
  Accounting: 'Accounting',
  PM: 'Project Manager',
  Viewer: 'Report Viewer',
};
