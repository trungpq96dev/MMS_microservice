export interface InventoryBalance {
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  onHandQuantity: number;
  reservedQuantity: number;
  inTransitQuantity: number;
  availableQuantity: number;
  minStockLevel: number | null;
  isBelowMinimum: boolean;
  lotCount: number;
  lastMovementAt: string | null;
}

export interface InventoryLot {
  id: number;
  lotNumber: string;
  materialId: number;
  materialCode: string;
  materialName: string;
  warehouseCode: string;
  binCode: string | null;
  receiptDate: string;
  unitCost: number;
  receivedQuantity: number;
  onHandQuantity: number;
  reservedQuantity: number;
  availableQuantity: number;
  status: string;
  /** 1 là lô FIFO phải lấy trước. */
  fifoRank: number;
}

export interface InventoryLedgerEntry {
  id: number;
  transactionType: string;
  transactionTypeLabel: string;
  materialCode: string;
  materialName: string;
  warehouseCode: string;
  lotNumber: string | null;
  quantityIn: number;
  quantityOut: number;
  balanceAfter: number;
  referenceType: string;
  referenceNo: string | null;
  userName: string | null;
  note: string | null;
  createdAt: string;
}

export interface InventoryReconciliation {
  materialCode: string;
  warehouseCode: string;
  balanceOnHand: number;
  ledgerOnHand: number;
  lotOnHand: number;
  /** Tổng số lượng nằm trong các kiện còn sẵn sàng. */
  packageOnHand: number;
  /** Số lô có kiện "rỗng": tổng kiện lớn hơn tồn của chính lô đó. */
  excessPackageLots: number;
  isMatched: boolean;
}

/** 'Expected' là kiện đã sinh QR lúc tạo PO nhưng hàng chưa về (spec 9.1). */
export type PackageStatus = 'Expected' | 'Available' | 'Issued' | 'Damaged' | 'InTransit';

/** Tồn gộp theo vị trí lưu trong kho (spec 10.1). */
export interface BinStock {
  warehouseCode: string;
  /** null: lô chưa được chỉ định vị trí, hàng nằm đâu đó trong kho. */
  binCode: string | null;
  binName: string | null;
  materialCode: string;
  materialName: string;
  uomCode: string;
  onHandQuantity: number;
  availableQuantity: number;
  lotCount: number;
  packageCount: number;
  oldestReceiptDate: string | null;
}

export interface PackageItem {
  id: number;
  packageNumber: string;
  materialId: number;
  materialCode: string;
  materialName: string;
  warehouseCode: string;
  binCode: string | null;
  lotNumber: string | null;
  lotReceiptDate: string | null;
  quantity: number;
  status: PackageStatus;
  statusLabel: string;
}

export interface StockMovementKpi {
  documentCount: number;
  totalQuantity: number;
  totalAmount: number;
  secondaryPackageCount: number;
}

export interface StockMovementSummaryRow {
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  primaryQuantity: number;
  transferQuantity: number;
  totalQuantity: number;
  totalAmount: number;
  movementCount: number;
  currentOnHand: number;
  lastMovementAt: string;
}

export interface InboundReceiptRow {
  id: number;
  receiptNumber: string;
  purchaseOrderId: number;
  poNumber: string;
  supplierName: string;
  warehouseCode: string;
  receivedByName: string;
  receiptDate: string;
  receivedAt: string;
  totalQuantity: number;
  totalAmount: number;
  lineCount: number;
}

export interface ExpectedPackageRow {
  id: number;
  packageNumber: string;
  materialCode: string;
  materialName: string;
  uomCode: string;
  warehouseCode: string;
  quantity: number;
  purchaseOrderId: number | null;
  poNumber: string | null;
  createdAt: string;
}

export interface OutboundIssueRow {
  id: number;
  transactionNumber: string;
  issueRequestId: number;
  requestNumber: string;
  departmentCode: string;
  departmentName: string;
  warehouseCode: string;
  issuedByName: string;
  transactionDate: string;
  totalQuantity: number;
  totalAmount: number;
  isShortClosed: boolean;
  closingReason: string | null;
  lineCount: number;
}

/**
 * Mỗi cột text trên bảng là một ô lọc riêng, thay cho một ô tìm kiếm gộp.
 * Ô gộp phải OR qua mọi cột nên càng nhiều dữ liệu càng chậm; lọc theo cột
 * thì các điều kiện AND với nhau và chỉ chạm đúng cột đang lọc.
 */
export interface StockMovementFilter {
  warehouseId?: number | null;
  transactionType?: string | null;
  fromUtc?: string | null;
  toUtc?: string | null;

  /** Cả hai màn: tab tổng hợp và tab nhật ký. */
  material?: string | null;
  document?: string | null;

  /** Màn nhập kho: tab phiếu nhận PO và tab kiện chờ về. */
  receipt?: string | null;
  poNumber?: string | null;
  supplier?: string | null;
  package?: string | null;

  /** Màn xuất kho: tab phiếu xuất kho. */
  issueNote?: string | null;
  issueRequest?: string | null;
  department?: string | null;
}

export interface InboundStockBoard {
  kpi: StockMovementKpi;
  summaries: StockMovementSummaryRow[];
  ledger: {
    items: InventoryLedgerEntry[];
    page: number;
    pageSize: number;
    totalCount: number;
  };
  recentReceipts: InboundReceiptRow[];
  expectedPackages: ExpectedPackageRow[];
}

export interface OutboundStockBoard {
  kpi: StockMovementKpi;
  summaries: StockMovementSummaryRow[];
  ledger: {
    items: InventoryLedgerEntry[];
    page: number;
    pageSize: number;
    totalCount: number;
  };
  recentIssues: OutboundIssueRow[];
}

export interface OutboundDailyMatrixFilter {
  fromDate?: string | null;
  toDate?: string | null;
  tzOffsetMinutes?: number;
  warehouseId?: number | null;
  transactionType?: string | null;
  material?: string | null;
}

export interface OutboundDailyCell {
  date: string;
  outQuantity: number;
  remainingStock: number;
}

export interface OutboundDailyRow {
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  minStock: number;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  openingStock: number;
  totalOut: number;
  currentStock: number;
  days: OutboundDailyCell[];
}

export interface OutboundDailyMatrix {
  fromDate: string;
  toDate: string;
  dates: string[];
  rows: OutboundDailyRow[];
}

export interface InboundDailyCell {
  date: string;
  inQuantity: number;
  remainingStock: number;
}

export interface InboundDailyRow {
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  minStock: number;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  openingStock: number;
  totalIn: number;
  currentStock: number;
  days: InboundDailyCell[];
}

export interface InboundDailyMatrix {
  fromDate: string;
  toDate: string;
  dates: string[];
  rows: InboundDailyRow[];
}

export interface InventoryDailyReconciliationFilter {
  fromDate?: string | null;
  toDate?: string | null;
  tzOffsetMinutes?: number;
  warehouseId?: number | null;
  material?: string | null;
}

export interface InventoryDailyReconCell {
  date: string;
  inQuantity: number;
  outQuantity: number;
  endStock: number;
}

export interface InventoryDailyReconRow {
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  minStock: number;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  openingStock: number;
  totalIn: number;
  totalOut: number;
  closingStock: number;
  currentStock: number;
  days: InventoryDailyReconCell[];
}

export interface InventoryDailyReconciliation {
  fromDate: string;
  toDate: string;
  dates: string[];
  rows: InventoryDailyReconRow[];
}
