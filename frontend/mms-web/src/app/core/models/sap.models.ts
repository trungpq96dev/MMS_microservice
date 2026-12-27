/** Đối chiếu SAP và kỳ kế toán (spec 12). */

export interface FiscalPeriod {
  id: number;
  periodCode: string;
  year: number;
  month: number;
  startDate: string;
  endDate: string;
  status: 'Open' | 'Closed';
  statusLabel: string;
  quantityTolerance: number;
  amountTolerancePercent: number;
  amountToleranceAbsolute: number;
  closedAt: string | null;
  closedByFullName: string | null;
  closeNote: string | null;
  reopenedAt?: string | null;
  reopenedByFullName?: string | null;
  reopenReason?: string | null;
}

export interface FiscalPeriodHistory {
  id: number;
  fiscalPeriodId: number;
  periodCode: string;
  action: 'Opened' | 'Closed' | 'Reopened';
  reason: string | null;
  performedByUserId: number;
  performedByFullName: string;
  performedAt: string;
}

export interface SapImportBatch {
  id: number;
  batchNumber: string;
  fiscalPeriodId: number;
  periodCode: string;
  periodStatus: string;
  fileName: string;
  fileFormat: string;
  fileSizeBytes: number;
  status: 'Rejected' | 'Validated' | 'Reconciled';
  statusLabel: string;
  totalRows: number;
  validRows: number;
  errorRows: number;
  lastRunNumber: number;
  importedByFullName: string;
  importedAt: string;
  notes: string | null;
}

export interface SapImportDetail {
  id: number;
  rowNumber: number;
  materialCode: string | null;
  materialName: string | null;
  warehouseCode: string | null;
  quantityIn: number | null;
  quantityOut: number | null;
  amount: number | null;
  averagePrice: number | null;
  isValid: boolean;
  errorMessage: string | null;
  rawLine: string | null;
}

export interface SapImportResult {
  batch: SapImportBatch;
  invalidRows: SapImportDetail[];
}

export type ReconciliationResultType =
  | 'Matched'
  | 'QuantityMismatch'
  | 'PriceDifference'
  | 'BudgetDifference'
  | 'MissingInSap'
  | 'MissingInMms';

export interface ReconciliationRow {
  id: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string | null;
  mmsQuantityIn: number;
  mmsQuantityOut: number;
  mmsAmount: number;
  mmsAveragePrice: number | null;
  sapQuantityIn: number;
  sapQuantityOut: number;
  sapAmount: number;
  sapAveragePrice: number | null;
  quantityDifference: number;
  amountDifference: number;
  priceDifference: number | null;
  resultType: ReconciliationResultType;
  resultTypeLabel: string;
  withinTolerance: boolean;
  isResolved: boolean;
}

export interface ReconciliationSummary {
  batchId: number;
  batchNumber: string;
  periodCode: string;
  periodStatus: string;
  runNumber: number;
  runAt: string;
  totalMaterials: number;
  matchedCount: number;
  quantityMismatchCount: number;
  priceDifferenceCount: number;
  budgetDifferenceCount: number;
  missingInSapCount: number;
  missingInMmsCount: number;
  blockingCount: number;
  canClosePeriod: boolean;
  rows: ReconciliationRow[];
}

export type AdjustmentType = 'BudgetTopUp' | 'PriceCorrection' | 'QuantityNote';

export interface AccountingAdjustment {
  id: number;
  adjustmentNumber: string;
  materialId: number;
  materialCode: string;
  materialName: string;
  departmentCode: string | null;
  adjustmentType: AdjustmentType;
  adjustmentTypeLabel: string;
  amount: number | null;
  reason: string;
  budgetTransactionId: number | null;
  createdByFullName: string;
  createdAt: string;
}

export interface CreateAdjustmentRequest {
  materialId: number;
  adjustmentType: AdjustmentType;
  departmentId?: number | null;
  budgetPeriodId?: number | null;
  amount?: number | null;
  reason: string;
}

export interface CreatePeriodRequest {
  year: number;
  month: number;
  quantityTolerance?: number | null;
  amountTolerancePercent?: number | null;
  amountToleranceAbsolute?: number | null;
}
