import { RoleCodes } from '../models/auth.models';

/**
 * Bảng vai trò mặc định dùng làm fallback cho route cũ khi phiên chưa đồng bộ mảng permissions.
 * Nguồn sự thật chính là tập Permission động trong dbo.RolePermissions (quản trị tại System -> Roles).
 */
export const RouteRoles = {
  Approvals: [RoleCodes.Admin, RoleCodes.Leader, RoleCodes.Gps] as readonly string[],

  ApprovalMatrix: [RoleCodes.Admin, RoleCodes.Pm] as readonly string[],

  WarehouseOps: [
    RoleCodes.Admin,
    RoleCodes.WarehouseManager,
    RoleCodes.WarehouseStaff,
    RoleCodes.Gps,
  ] as readonly string[],

  IssueRequestCreate: [RoleCodes.Admin, RoleCodes.Requester] as readonly string[],

  PurchaseOrdersRead: [
    RoleCodes.Admin,
    RoleCodes.Pm,
    RoleCodes.Buyer,
    RoleCodes.Gps,
    RoleCodes.WarehouseManager,
    RoleCodes.WarehouseStaff,
    RoleCodes.Accounting,
    RoleCodes.Viewer,
  ] as readonly string[],

  PurchaseOrdersWrite: [RoleCodes.Admin, RoleCodes.Pm, RoleCodes.Buyer, RoleCodes.Gps] as readonly string[],

  Budgets: [
    RoleCodes.Admin,
    RoleCodes.Accounting,
    RoleCodes.Leader,
    RoleCodes.Requester,
    RoleCodes.Gps,
    RoleCodes.Pm,
    RoleCodes.Viewer,
  ] as readonly string[],

  StockMovements: [
    RoleCodes.Admin,
    RoleCodes.WarehouseManager,
    RoleCodes.WarehouseStaff,
    RoleCodes.Gps,
    RoleCodes.Pm,
    RoleCodes.Accounting,
    RoleCodes.Viewer,
  ] as readonly string[],

  Warehouses: [
    RoleCodes.Admin,
    RoleCodes.WarehouseManager,
    RoleCodes.WarehouseStaff,
    RoleCodes.Gps,
    RoleCodes.Pm,
  ] as readonly string[],

  Departments: [RoleCodes.Admin, RoleCodes.Pm, RoleCodes.Accounting] as readonly string[],

  Suppliers: [
    RoleCodes.Admin,
    RoleCodes.Pm,
    RoleCodes.Buyer,
    RoleCodes.Gps,
    RoleCodes.WarehouseManager,
    RoleCodes.WarehouseStaff,
    RoleCodes.Accounting,
  ] as readonly string[],

  MasterCatalog: [
    RoleCodes.Admin,
    RoleCodes.Pm,
    RoleCodes.Gps,
    RoleCodes.WarehouseManager,
    RoleCodes.WarehouseStaff,
  ] as readonly string[],

  UserManage: [RoleCodes.Admin] as readonly string[],

  Sap: [RoleCodes.Admin, RoleCodes.Accounting, RoleCodes.Pm] as readonly string[],

  Operations: [RoleCodes.Admin, RoleCodes.Pm] as readonly string[],
} as const;
