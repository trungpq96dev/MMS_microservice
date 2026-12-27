import { PackageItem } from './inventory.models';

export type PurchaseOrderStatus =
  | 'Draft'
  | 'Submitted'
  | 'Sent'
  | 'PartiallyReceived'
  | 'Completed'
  | 'Cancelled'
  | 'CancelRequested';

export type ReceivingScanType = 'Package' | 'Loose';

/** Display labels and tones for purchase order status chips. */
export const PurchaseOrderStatusInfo: Record<
  PurchaseOrderStatus,
  { label: string; tone: 'neutral' | 'pending' | 'ok' | 'bad' }
> = {
  Draft: { label: 'Draft', tone: 'neutral' },
  Submitted: { label: 'Submitted', tone: 'pending' },
  Sent: { label: 'Sent to Supplier', tone: 'pending' },
  PartiallyReceived: { label: 'Partially Received', tone: 'pending' },
  Completed: { label: 'Fully Received', tone: 'ok' },
  Cancelled: { label: 'Cancelled', tone: 'bad' },
  CancelRequested: { label: 'Cancelling · Waiting for Warehouse', tone: 'pending' },
};

export interface PurchaseOrderLine {
  id: number;
  lineNumber: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  orderedQuantity: number;
  receivedQuantity: number;
  remainingQuantity: number;
  unitPrice: number;
  lineAmount: number;
  packingRequired: boolean;
  masterMaterialSize: number;
  /** Number of QR packages generated for this material. */
  packageCount: number;
  note: string | null;
}

export interface PurchaseOrder {
  /** Set when the warehouse declined the last cancellation because goods had arrived. */
  cancelRejectedBecause?: string | null;
  id: number;
  poNumber: string;
  supplierId: number | null;
  supplierName: string;
  supplierCode: string | null;
  supplierEmail: string | null;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  binId: number | null;
  binCode: string | null;
  orderDate: string;
  expectedDate: string | null;
  status: PurchaseOrderStatus;
  statusLabel: string;
  totalAmount: number;
  receivedPercent: number;
  notes: string | null;
  cancelReason: string | null;
  createdByUserName: string;
  createdByFullName: string;
  submittedAt: string | null;
  sentAt: string | null;
  completedAt: string | null;
  createdAt: string;
  rowVersion: string;
  lines: PurchaseOrderLine[];
}

export interface PurchaseOrderListItem {
  id: number;
  poNumber: string;
  supplierName: string;
  warehouseCode: string;
  orderDate: string;
  expectedDate: string | null;
  status: PurchaseOrderStatus;
  statusLabel: string;
  totalAmount: number;
  receivedPercent: number;
  lineCount: number;
  createdByUserId: number;
  createdByFullName: string;
}

export interface PurchaseOrderLineInput {
  materialId: number;
  orderedQuantity: number;
  unitPrice: number;
  note: string | null;
}

export interface SavePurchaseOrderInput {
  supplierId?: number | null;
  supplierName: string;
  supplierCode: string | null;
  supplierEmail?: string | null;
  warehouseId: number;
  binId: number | null;
  orderDate: string;
  expectedDate: string | null;
  notes: string | null;
  lines: PurchaseOrderLineInput[];
}

export interface ReceivingScan {
  id: number;
  scanId: string;
  scanType: ReceivingScanType;
  packageNumber: string | null;
  purchaseOrderDetailId: number;
  materialCode: string;
  quantity: number;
  /** Posted to a goods receipt; cannot be voided once posted. */
  isPosted: boolean;
  scannedByFullName: string;
  createdAt: string;
  voidedAt: string | null;
  voidReason: string | null;
}

export interface GoodsReceiptLine {
  purchaseOrderDetailId: number;
  materialCode: string;
  materialName: string;
  lotNumber: string;
  quantity: number;
  unitCost: number;
  lineAmount: number;
}

export interface GoodsReceipt {
  id: number;
  receiptNumber: string;
  purchaseOrderId: number;
  poNumber: string;
  warehouseCode: string;
  binCode: string | null;
  receiptDate: string;
  receivedAt: string;
  receivedByFullName: string;
  totalQuantity: number;
  totalAmount: number;
  notes: string | null;
  lines: GoodsReceiptLine[];
}

export interface ReceivingLine {
  purchaseOrderDetailId: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  packingRequired: boolean;
  masterMaterialSize: number;
  orderedQuantity: number;
  receivedQuantity: number;
  /** Scanned but not yet posted to a goods receipt. */
  pendingQuantity: number;
  remainingQuantity: number;
  /** Number of packages still expected to arrive. */
  expectedPackageCount: number;
  /** Lý do nhận thiếu chọn từ master Shortage Reasons; null khi chưa chọn. */
  shortageReasonId: number | null;
  shortageReasonCode: string | null;
  shortageReasonName: string | null;
  shortageReasonNameVi: string | null;
  /** Đã xử lý: nhận đủ (kể cả phần chờ chốt), hoặc đã chọn lý do. */
  isSettled: boolean;
}

export interface ReceivingBoard {
  purchaseOrderId: number;
  poNumber: string;
  supplierName: string;
  warehouseCode: string;
  binCode: string | null;
  status: PurchaseOrderStatus;
  statusLabel: string;
  canReceive: boolean;
  canConfirm: boolean;
  /** Đóng đơn được dù thiếu: mọi dòng thiếu đều đã chọn lý do. */
  canCloseShort: boolean;
  shortLineCount: number;
  settledShortLineCount: number;
  orderedQuantity: number;
  receivedQuantity: number;
  pendingQuantity: number;
  progressPercent: number;
  lines: ReceivingLine[];
  pendingScans: ReceivingScan[];
  receipts: GoodsReceipt[];
}

export interface ScanReceivingPackageInput {
  scanId: string;
  packageNumber: string;
  clientScannedAt: string | null;
  note: string | null;
}

/**
 * Quét mã vật tư ở màn barcode. Không có quantity: số lượng mỗi lần quét do
 * server quyết theo cấu hình vật tư của chính dòng đơn.
 */
export interface ScanPartInput {
  scanId: string;
  materialCode: string;
  clientScannedAt: string | null;
  note: string | null;
}

export interface ReceiveLooseInput {
  scanId: string;
  purchaseOrderDetailId: number;
  quantity: number;
  clientScannedAt: string | null;
  note: string | null;
}

export interface PendingReceivingOrder {
  purchaseOrderId: number;
  poNumber: string;
  supplierName: string;
  supplierCode: string | null;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  orderDate: string;
  expectedDate: string | null;
  status: PurchaseOrderStatus;
  statusLabel: string;
  totalAmount: number;
  orderedQuantity: number;
  receivedQuantity: number;
  progressPercent: number;
  lineCount: number;
  expectedPackageCount: number;
}

export interface GoodsReceiptKpi {
  receiptCount: number;
  totalQuantity: number;
  totalAmount: number;
  pendingPoCount: number;
}

export interface GoodsReceiptListItem {
  id: number;
  receiptNumber: string;
  purchaseOrderId: number;
  poNumber: string;
  supplierName: string;
  supplierCode: string | null;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  binCode: string | null;
  receiptDate: string;
  receivedAt: string;
  receivedByFullName: string;
  totalQuantity: number;
  totalAmount: number;
  notes: string | null;
  lineCount: number;
  packageCount: number;
}

export interface GoodsReceiptSearchResult {
  kpi: GoodsReceiptKpi;
  receipts: {
    items: GoodsReceiptListItem[];
    page: number;
    pageSize: number;
    totalCount: number;
  };
}

export interface GoodsReceiptDetailLine {
  id: number;
  purchaseOrderDetailId: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  lotId: number;
  lotNumber: string;
  quantity: number;
  unitCost: number;
  lineAmount: number;
  orderedQuantity: number;
  cumulativeReceivedQuantity: number;
}

export interface GoodsReceiptScanItem {
  id: number;
  scanType: string;
  packageNumber: string | null;
  materialCode: string;
  materialName: string;
  quantity: number;
  scannedByFullName: string;
  createdAt: string;
}

export interface GoodsReceiptDetail {
  id: number;
  receiptNumber: string;
  purchaseOrderId: number;
  poNumber: string;
  supplierName: string;
  supplierCode: string | null;
  supplierEmail: string | null;
  orderDate: string;
  expectedDate: string | null;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  binCode: string | null;
  receiptDate: string;
  receivedAt: string;
  receivedByFullName: string;
  totalQuantity: number;
  totalAmount: number;
  notes: string | null;
  lines: GoodsReceiptDetailLine[];
  scans: GoodsReceiptScanItem[];
}

export interface RecordReceivingDiscrepancyInput {
  sourceDetailId: number | null;
  materialId: number;
  packageId: number | null;
  expectedQuantity: number;
  acceptedQuantity: number;
  rejectedQuantity: number;
  damagedQuantity: number;
  reason: string;
}

export interface ReceivingDiscrepancy {
  id: number;
  sourceType: 'PurchaseOrder' | 'InboundRequest' | 'StockTransfer';
  sourceId: number;
  sourceNumber: string;
  sourceDetailId: number | null;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  warehouseId: number;
  warehouseCode: string;
  packageId: number | null;
  packageNumber: string | null;
  expectedQuantity: number;
  acceptedQuantity: number;
  rejectedQuantity: number;
  damagedQuantity: number;
  reason: string;
  recordedByUserId: number;
  recordedByFullName: string;
  deviceId: string | null;
  createdAt: string;
}

export type { PackageItem };
