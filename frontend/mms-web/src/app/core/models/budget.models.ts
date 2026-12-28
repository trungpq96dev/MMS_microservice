/** Department budget for a single period — all six figures per spec 4.2. */
export interface DepartmentBudget {
  id: number;
  departmentId: number;
  departmentCode: string | null;
  departmentName: string | null;
  budgetPeriodId: number;
  budgetPeriodCode: string | null;
  budgetAmount: number;
  adjustedAmount: number;
  reservedAmount: number;
  usedAmount: number;
  refundedAmount: number;
  availableAmount: number;
}

export interface BudgetTransaction {
  id: number;
  transactionType: BudgetTransactionType;
  amount: number;
  issueRequestId: number | null;
  requestNumber: string | null;
  referenceNo: string | null;
  reason: string | null;
  balanceAfter: number;
  createdByUserName: string | null;
  createdAt: string;
}

export type BudgetTransactionType = 'Reserve' | 'Consume' | 'Refund' | 'Adjustment';

export const BudgetTransactionLabels: Record<BudgetTransactionType, string> = {
  Reserve: 'Reserved',
  Consume: 'Consumed',
  Refund: 'Refunded',
  Adjustment: 'Adjustment',
};

export interface BudgetPreview {
  departmentId: number;
  departmentName: string | null;
  budgetPeriodId: number;
  budgetPeriodCode: string | null;
  availableAmount: number;
  requiredAmount: number;
  shortfallAmount: number;
  isSufficient: boolean;
  hasBudgetRecord: boolean;
}

/** A single reconciliation row comparing budget balance against the ledger. */
export interface BudgetReconciliation {
  departmentBudgetId: number;
  departmentCode: string;
  balanceCommitted: number;
  ledgerCommitted: number;
  balanceRefunded: number;
  ledgerRefunded: number;
  balanceAdjusted: number;
  ledgerAdjusted: number;
  isMatched: boolean;
}

export interface AdjustBudgetRequest {
  departmentId: number;
  budgetPeriodId: number;
  amount: number;
  reason: string;
}

/** Ngân sách gốc cấp cho một phòng ban trong một kỳ. */
export interface BudgetAllocation {
  departmentId: number;
  amount: number;
}

export interface OpenBudgetPeriodRequest {
  year: number;
  allocations: BudgetAllocation[];
}

export interface CostCenterItem {
  id: number;
  code: string;
  name: string;
  departmentId: number;
  departmentCode: string;
  departmentName: string;
  isDefault: boolean;
  contactName: string;
  contactEmail: string;
  contactPhone: string | null;
}

export interface WbsCodeItem {
  id: number;
  code: string;
  name: string;
  category: string;
  costCenterId: number;
  costCenterCode: string;
  costCenterName: string;
  departmentId: number;
  departmentCode: string;
  departmentName: string;
  monthlyBudget: number;
  contactName: string;
  contactEmail: string;
  contactPhone: string | null;
  validFrom: string;
  validTo: string;
}

export interface CreateWbsCodeRequest {
  code: string;
  name: string;
  category: string;
  costCenterId: number;
  departmentId: number;
  monthlyBudget: number;
  contactName: string;
  contactEmail: string;
  contactPhone?: string | null;
}

export interface MonthlyBudgetCheckRow {
  wbsCodeId: number;
  wbsCode: string;
  wbsName: string;
  category: string;
  costCenterId: number;
  costCenterCode: string;
  costCenterName: string;
  departmentId: number;
  departmentCode: string;
  departmentName: string;
  yearMonth: string;
  monthlyBudget: number;
  reservedAmount: number;
  usedAmount: number;
  remainingAmount: number;
  requestCount: number;
  contactName: string;
  contactEmail: string;
  contactPhone: string | null;
  topUpRequestCount: number;
}

export interface WbsUsageTraceRow {
  wbsCode: string;
  wbsName: string;
  costCenterCode: string;
  costCenterName: string;
  departmentId: number;
  departmentCode: string;
  departmentName: string;
  issueRequestId: number;
  requestNumber: string;
  requestDate: string;
  approvalStatus: string;
  fulfillmentStatus: string;
  requesterFullName: string;
  issueRequestDetailId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  requestedQuantity: number;
  issuedQuantity: number;
  unitPrice: number;
  budgetAmount: number;
  issuedAmount: number;
  budgetRequired: boolean;
}

export interface BudgetTopUpRequestInput {
  yearMonth: string;
  departmentId: number;
  costCenterId?: number | null;
  wbsCodeId?: number | null;
  requestedAmount: number;
  reason: string;
}

export interface BudgetTopUpRequestResult {
  id: number;
  yearMonth: string;
  contactName: string;
  contactEmail: string;
  requestedAmount: number;
  emailSent: boolean;
}
