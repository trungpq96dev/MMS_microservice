// =========================================================== PURCHASE REQUESTS (PR) ==

export type PurchaseRequestStatus =
  | 'Draft'
  | 'Submitted'
  | 'Approved'
  | 'Rejected'
  | 'ConvertedToPO'
  | 'Cancelled';

export interface LowStockSuggestion {
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  standardPrice: number;
  currentStock: number;
  minStockLevel: number;
  expectedQuantity: number;
  suggestedQuantity: number;
}

export interface PurchaseRequestListItem {
  id: number;
  prNumber: string;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  requiredDate: string | null;
  purpose: string;
  status: PurchaseRequestStatus;
  statusLabel: string;
  estimatedAmount: number;
  requesterFullName: string;
  approvedByFullName: string | null;
  approvedAt: string | null;
  convertedPurchaseOrderId: number | null;
  convertedPoNumber: string | null;
  lineCount: number;
  createdAt: string;
}

export interface PurchaseRequestLine {
  id: number;
  lineNumber: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  suggestedSupplierId: number | null;
  supplierCode: string | null;
  supplierName: string | null;
  requestedQuantity: number;
  estimatedUnitPrice: number;
  lineAmount: number;
  note: string | null;
}

export interface PurchaseRequestDetail {
  id: number;
  prNumber: string;
  requesterUserId: number;
  requesterFullName: string;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  requiredDate: string | null;
  purpose: string;
  status: PurchaseRequestStatus;
  statusLabel: string;
  estimatedAmount: number;
  approvedByFullName: string | null;
  approvedAt: string | null;
  rejectionReason: string | null;
  convertedPurchaseOrderId: number | null;
  convertedPoNumber: string | null;
  notes: string | null;
  createdAt: string;
  lines: PurchaseRequestLine[];
}

export interface SavePurchaseRequestInput {
  warehouseId: number;
  requiredDate: string | null;
  purpose: string;
  notes: string | null;
  lines: {
    materialId: number;
    suggestedSupplierId: number | null;
    requestedQuantity: number;
    estimatedUnitPrice: number | null;
    note: string | null;
  }[];
}

// =========================================================== PO MONTH (MONTHLY PLAN) ==

export type MonthlyPlanStatus = 'Draft' | 'Submitted' | 'Approved' | 'Closed';

export interface MonthlyPlanSuggestion {
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  supplierId: number | null;
  unitPrice: number;
  currentStock: number;
  minStockLevel: number;
  expectedQuantity: number;
  avgMonthlyUsage: number;
  suggestedQuantity: number;
}

export interface MonthlyPlanListItem {
  id: number;
  planCode: string;
  planYear: number;
  planMonth: number;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  status: MonthlyPlanStatus;
  statusLabel: string;
  totalPlannedAmount: number;
  notes: string | null;
  createdByFullName: string;
  approvedByFullName: string | null;
  approvedAt: string | null;
  createdAt: string;
  itemCount: number;
  totalPlannedQuantity: number;
  totalOrderedQuantity: number;
  totalReceivedQuantity: number;
  orderedPercent: number;
  receivedPercent: number;
}

export interface MonthlyPlanItem {
  id: number;
  planId: number;
  supplierId: number | null;
  supplierCode: string | null;
  supplierName: string | null;
  supplierEmail: string | null;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  currentStockSnapshot: number;
  minStockLevel: number;
  avgMonthlyUsage: number;
  suggestedQuantity: number;
  plannedQuantity: number;
  unitPrice: number;
  plannedAmount: number;
  orderedQuantity: number;
  receivedQuantity: number;
  remainingToOrder: number;
  note: string | null;
}

export interface MonthlyPlanLinkedPo {
  id: number;
  poNumber: string;
  supplierName: string;
  status: string;
  statusLabel: string;
  totalAmount: number;
  orderDate: string;
}

export interface MonthlyPlanLinkedInbound {
  id: number;
  requestNumber: string;
  supplierName: string;
  status: string;
  statusLabel: string;
  totalAmount: number;
  requestDate: string;
}

export interface MonthlyPlanDetail {
  id: number;
  planCode: string;
  planYear: number;
  planMonth: number;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  status: MonthlyPlanStatus;
  statusLabel: string;
  totalPlannedAmount: number;
  notes: string | null;
  createdByFullName: string;
  approvedByFullName: string | null;
  approvedAt: string | null;
  createdAt: string;
  items: MonthlyPlanItem[];
  linkedOrders: MonthlyPlanLinkedPo[];
  linkedInbounds: MonthlyPlanLinkedInbound[];
}

export interface MonthlyPlanItemInput {
  materialId: number;
  supplierId: number | null;
  currentStockSnapshot: number;
  minStockLevel: number;
  avgMonthlyUsage: number;
  suggestedQuantity: number;
  plannedQuantity: number;
  unitPrice: number;
  note: string | null;
}
