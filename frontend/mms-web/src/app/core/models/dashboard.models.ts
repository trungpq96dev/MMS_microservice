/** Số liệu màn hình tổng quan (spec 15.1). Mọi con số do Backend tính. */

export type DashboardStatFormat = 'number' | 'currency';

export interface DashboardStat {
  key: string;
  label: string;
  value: number;
  format: DashboardStatFormat;
  hint: string;
  trendPercent: number | null;
  subValue: string | null;
}

export interface DashboardBudget {
  departmentId: number;
  departmentCode: string;
  departmentName: string;
  periodCode: string;
  periodStartDate: string;
  periodEndDate: string;
  allocatedAmount: number;
  reservedAmount: number;
  usedAmount: number;
  availableAmount: number;
  consumedPercent: number;
}

export interface DashboardLowStock {
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  warehouseCode: string;
  onHandQuantity: number;
  minStockLevel: number;
  shortfallQuantity: number;
}

export interface DashboardMonthlyFlow {
  monthLabel: string;
  year: number;
  month: number;
  receivedQuantity: number;
  issuedQuantity: number;
}

export interface DashboardTask {
  entityId: number;
  number: string;
  title: string;
  status: string;
  statusLabel: string;
  actorName: string;
  at: string;
  /** Hạn giữ phiên lấy hàng; null với việc chờ duyệt. */
  dueAt: string | null;
  route: string;
}

export interface DashboardActivity {
  id: number;
  action: string;
  entityType: string;
  entityId: string | null;
  actorName: string;
  description: string;
  at: string;
  tone: 'info' | 'success' | 'warning' | 'danger';
  route: string | null;
}

export interface DashboardAlert {
  id: string;
  severity: 'info' | 'success' | 'warning' | 'danger';
  title: string;
  detail: string;
  at: string;
  route: string | null;
}

export interface Dashboard {
  stats: DashboardStat[];
  budgets: DashboardBudget[];
  lowStock: DashboardLowStock[];
  monthlyFlow: DashboardMonthlyFlow[];
  pendingApprovals: DashboardTask[];
  activePicking: DashboardTask[];
  recentActivities: DashboardActivity[];
  systemAlerts: DashboardAlert[];
  days: number;
  generatedAt: string;
}
