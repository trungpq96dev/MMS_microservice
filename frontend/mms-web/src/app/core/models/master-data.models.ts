export interface MaterialListItem {
  id: number;
  materialCode: string;
  materialName: string;
  categoryName: string | null;
  uomCode: string | null;
  supplierId: number | null;
  supplierCode: string | null;
  supplierName: string | null;
  defaultWarehouseCode: string | null;
  defaultWarehouseId?: number | null;
  destinationWarehouseId?: number | null;
  destinationWarehouseCode?: string | null;
  defaultBinId?: number | null;
  defaultBinCode?: string | null;
  defaultBinName?: string | null;
  expiryDate?: string | null;
  budgetRequired: boolean;
  packingRequired: boolean;
  masterMaterialSize: number;
  allowSizeRounding: boolean;
  fifoRequired: boolean;
  standardPrice: number;
  isActive: boolean;
  materialRoutingType?: 'Normal' | 'Paint' | 'Special';
}

export interface MaterialDetail {
  id: number;
  materialCode: string;
  materialName: string;
  description: string | null;
  categoryId: number;
  categoryCode: string | null;
  categoryName: string | null;
  uomId: number;
  uomCode: string | null;
  uomName: string | null;
  supplierId: number | null;
  supplierCode: string | null;
  supplierName: string | null;
  defaultWarehouseId: number | null;
  defaultWarehouseCode: string | null;
  defaultWarehouseName: string | null;
  destinationWarehouseId: number | null;
  destinationWarehouseCode: string | null;
  destinationWarehouseName: string | null;
  defaultBinId?: number | null;
  defaultBinCode?: string | null;
  defaultBinName?: string | null;
  expiryDate?: string | null;
  budgetRequired: boolean;
  packingRequired: boolean;
  masterMaterialSize: number;
  allowSizeRounding: boolean;
  fifoRequired: boolean;
  standardPrice: number;
  minStockLevel: number | null;
  isActive: boolean;
  createdAt: string;
  updatedAt: string | null;
  /** Token optimistic concurrency, phải gửi lại nguyên vẹn khi cập nhật. */
  rowVersion: string;
  materialRoutingType?: 'Normal' | 'Paint' | 'Special';
}

export interface CreateMaterialRequest {
  materialCode: string;
  materialName: string;
  description: string | null;
  categoryId: number;
  uomId: number;
  supplierId: number | null;
  defaultWarehouseId: number | null;
  destinationWarehouseId: number | null;
  defaultBinId?: number | null;
  expiryDate?: string | null;
  budgetRequired: boolean;
  packingRequired: boolean;
  masterMaterialSize: number;
  allowSizeRounding: boolean;
  fifoRequired: boolean;
  standardPrice: number;
  minStockLevel: number | null;
  materialRoutingType?: 'Normal' | 'Paint' | 'Special';
}

export type UpdateMaterialRequest = Omit<CreateMaterialRequest, 'materialCode'> & {
  isActive: boolean;
  rowVersion: string;
};

export interface Department {
  id: number;
  code: string;
  name: string;
  managerUserId: number | null;
  managerUserName: string | null;
  isActive: boolean;
  rowVersion: string;
}

export interface CreateDepartmentRequest {
  code: string;
  name: string;
  managerUserId: number | null;
}

export interface UpdateDepartmentRequest {
  name: string;
  managerUserId: number | null;
  isActive: boolean;
  rowVersion: string;
}

export interface Warehouse {
  id: number;
  code: string;
  name: string;
  warehouseType: 'GPS' | 'Paint' | 'Special' | 'Other';
  description: string | null;
  isActive: boolean;
  rowVersion: string;
}

export interface CreateWarehouseRequest {
  code: string;
  name: string;
  warehouseType: 'GPS' | 'Paint' | 'Special' | 'Other';
  description: string | null;
}

export interface UpdateWarehouseRequest {
  name: string;
  warehouseType: 'GPS' | 'Paint' | 'Special' | 'Other';
  description: string | null;
  isActive: boolean;
  rowVersion: string;
}

export type BinPurpose = 'Storage' | 'Receiving' | 'Quarantine' | 'NG_Scrap' | 'Dispatch';

export interface WarehouseBin {
  id: number;
  warehouseId: number;
  warehouseCode: string | null;
  code: string;
  name: string | null;
  isActive: boolean;
  zoneCode?: string | null;
  rackCode?: string | null;
  shelfLevel?: string | null;
  binPurpose?: BinPurpose;
}

export interface CreateWarehouseBinRequest {
  code: string;
  name: string | null;
  zoneCode?: string | null;
  rackCode?: string | null;
  shelfLevel?: string | null;
  binPurpose?: BinPurpose;
}

export interface MaterialUomConversion {
  id: number;
  materialId: number;
  fromUomId: number;
  fromUomCode: string;
  fromUomName: string;
  toUomId: number;
  toUomCode: string;
  toUomName: string;
  conversionFactor: number;
  isDefaultPurchaseUom: boolean;
  isActive: boolean;
}

export interface UpsertMaterialUomConversionRequest {
  fromUomId: number;
  toUomId: number;
  conversionFactor: number;
  isDefaultPurchaseUom?: boolean;
}

export interface LookupItem {
  id: number;
  code: string;
  name: string;
}

export interface UserAdmin {
  id: number;
  userName: string;
  fullName: string;
  email: string;
  departmentId: number | null;
  departmentName: string | null;
  phoneNumber: string | null;
  jobTitle?: string | null;
  isActive: boolean;
  mustChangePassword: boolean;
  lastLoginAt: string | null;
  createdAt: string;
  roles: string[];
  rowVersion: string;
}

export interface CreateUserRequest {
  userName: string;
  password: string;
  fullName: string;
  email: string;
  departmentId: number | null;
  phoneNumber: string | null;
  jobTitle?: string | null;
  roleIds: number[];
  mustChangePassword: boolean;
}

export interface UpdateUserRequest {
  fullName: string;
  email: string;
  departmentId: number | null;
  phoneNumber: string | null;
  jobTitle?: string | null;
  isActive: boolean;
  mustChangePassword: boolean;
  roleIds: number[];
  rowVersion: string;
}

export interface ResetUserPasswordRequest {
  newPassword: string;
  mustChangePassword: boolean;
}

export interface PermissionItem {
  id: number;
  code: string;
  moduleGroup: string;
  menuKey: string;
  menuLabel: string;
  actionType: string;
  name: string;
  description: string | null;
  sortOrder: number;
}

export interface RoleMaster {
  id: number;
  code: string;
  name: string;
  description: string | null;
  isActive: boolean;
  createdAt: string;
  userCount: number;
  policies: string[];
}

export interface CreateRoleRequest {
  code: string;
  name: string;
  description: string | null;
  isActive: boolean;
  permissionCodes: string[];
}

export interface UpdateRoleRequest {
  name: string;
  description: string | null;
  isActive: boolean;
  permissionCodes?: string[];
}

export interface Supplier {
  id: number;
  code: string;
  name: string;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  address: string | null;
  isActive: boolean;
  createdAt: string;
  rowVersion: string;
}

export interface CreateSupplierRequest {
  code: string;
  name: string;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  address: string | null;
}

export interface UpdateSupplierRequest {
  name: string;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  address: string | null;
  isActive: boolean;
  rowVersion: string;
}

export interface MaterialCategoryMaster {
  id: number;
  code: string;
  name: string;
  isActive: boolean;
  createdAt: string;
  materialCount: number;
}

export interface CreateMaterialCategoryRequest {
  code: string;
  name: string;
}

export interface UpdateMaterialCategoryRequest {
  name: string;
  isActive: boolean;
}

export interface UnitOfMeasureMaster {
  id: number;
  code: string;
  name: string;
  decimalPlaces: number;
  isActive: boolean;
  materialCount: number;
}

export interface CreateUnitOfMeasureRequest {
  code: string;
  name: string;
  decimalPlaces: number;
}

export interface UpdateUnitOfMeasureRequest {
  name: string;
  decimalPlaces: number;
  isActive: boolean;
}

export interface BudgetPeriod {
  id: number;
  code: string;
  name: string;
  startDate: string;
  endDate: string;
  status: 'Open' | 'Closed';
}

/** Phạm vi áp dụng của lý do thiếu hàng. */
export type ShortageReasonScope = 'Picking' | 'Receiving' | 'Both';

/**
 * Danh mục của một dòng lookup. Giá trị lưu trong DB vẫn là Picking /
 * Receiving / Both (cột Scope) — đây chỉ là nhãn hiển thị, để các màn khác vẫn
 * lấy dữ liệu theo đúng danh mục qua /api/shortage-reasons/active?scope=...
 */
export const CategoryLabels: Record<ShortageReasonScope, string> = {
  Picking: 'Reason Picking',
  Receiving: 'Reason Received',
  Both: 'Reason Both',
};

/**
 * Lý do thiếu hàng (master dùng chung cho combobox Reason ở màn Picking bên
 * Issuing và màn Receiving bên Inbound).
 */
export interface ShortageReason {
  id: number;
  code: string;
  nameEn: string;
  nameVi: string;
  scope: ShortageReasonScope;
  sortOrder: number;
  isActive: boolean;
  createdAt: string;
}

export interface CreateShortageReasonRequest {
  nameEn: string;
  nameVi: string;
  scope: ShortageReasonScope;
  sortOrder?: number | null;
}

export interface UpdateShortageReasonRequest {
  nameEn: string;
  nameVi: string;
  scope: ShortageReasonScope;
  sortOrder: number;
  isActive: boolean;
}
