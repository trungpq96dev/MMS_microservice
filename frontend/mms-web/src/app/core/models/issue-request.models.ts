export type ApprovalStatus =
  | 'Draft'
  | 'Submitted'
  | 'LeaderApproved'
  | 'LeaderRejected'
  | 'GPSApproved'
  | 'GPSRejected'
  | 'Cancelled'
  | 'CancelRequested';

export type FulfillmentStatus = 'NotStarted' | 'Picking' | 'PartiallyIssued' | 'Completed';

/**
 * Display labels and tones for each approval status. "LeaderApproved" is shown as
 * "Pending GPS Approval" because that reflects its user-facing state: approved by Leader, awaiting GPS.
 */
export const ApprovalStatusInfo: Record<
  ApprovalStatus,
  { label: string; tone: 'neutral' | 'pending' | 'ok' | 'bad' }
> = {
  Draft: { label: 'Draft', tone: 'neutral' },
  Submitted: { label: 'Pending Leader Approval', tone: 'pending' },
  LeaderApproved: { label: 'Pending GPS Approval', tone: 'pending' },
  LeaderRejected: { label: 'Rejected by Leader', tone: 'bad' },
  GPSApproved: { label: 'Approved · Ready to Pick', tone: 'ok' },
  GPSRejected: { label: 'Rejected by GPS', tone: 'bad' },
  Cancelled: { label: 'Cancelled', tone: 'bad' },
  CancelRequested: { label: 'Cancelling · Waiting for Warehouse', tone: 'pending' },
};

export const FulfillmentStatusLabels: Record<FulfillmentStatus, string> = {
  NotStarted: 'Not Started',
  Picking: 'Picking',
  PartiallyIssued: 'Partially Issued',
  Completed: 'Completed',
};

export interface IssueRequestListItem {
  id: number;
  requestNumber: string;
  requesterFullName: string | null;
  departmentCode: string | null;
  departmentName: string | null;
  warehouseCode: string | null;
  requestDate: string;
  purpose: string;
  approvalStatus: ApprovalStatus;
  fulfillmentStatus: FulfillmentStatus;
  totalAmount: number;
  budgetAmount: number;
  lineCount: number;
  leaderUserName?: string | null;
  leaderFullName?: string | null;
  leaderApprovedAt?: string | null;
  gpsApprovedAt?: string | null;
  gpsDecision?: string | null;
}

export interface IssueRequestLine {
  id: number;
  lineNumber: number;
  materialId: number;
  materialCode: string | null;
  materialName: string | null;
  uomCode: string | null;
  warehouseId: number;
  warehouseCode: string | null;
  requestedQuantity: number;
  issuedQuantity: number;
  remainingQuantity: number;
  unitPrice: number;
  totalAmount: number;
  requiredDate: string | null;
  budgetRequired: boolean;
  packingRequired: boolean;
  fifoRequired: boolean;
  masterMaterialSize: number;
  note: string | null;
}

export interface IssueApproval {
  id: number;
  approvalLevel: 'Leader' | 'GPS';
  approverUserId: number;
  approverUserName: string;
  decision: 'Approved' | 'Rejected';
  comment: string | null;
  createdAt: string;
}

export interface IssueRequestDetail {
  id: number;
  requestNumber: string;
  requesterUserId: number;
  requesterUserName: string | null;
  requesterFullName: string | null;
  departmentId: number;
  departmentCode: string | null;
  departmentName: string | null;
  warehouseId: number;
  warehouseCode: string | null;
  warehouseName: string | null;
  budgetPeriodId: number;
  budgetPeriodCode: string | null;
  requestDate: string;
  requiredDate: string | null;
  purpose: string;
  notes: string | null;
  approvalStatus: ApprovalStatus;
  fulfillmentStatus: FulfillmentStatus;
  totalAmount: number;
  budgetAmount: number;
  issuedAmount: number;
  submittedAt: string | null;
  completedAt: string | null;
  closingReason: string | null;
  /** Set when the warehouse declined the last cancellation because picking had already started. */
  cancelRejectedBecause?: string | null;
  createdAt: string;
  updatedAt: string | null;
  rowVersion: string;
  lines: IssueRequestLine[];
  approvals: IssueApproval[];
  leaderUserName?: string | null;
  leaderFullName?: string | null;
  leaderApprovedAt?: string | null;
  gpsApprovedAt?: string | null;
  departmentBudgetAllocated?: number | null;
  departmentBudgetAvailable?: number | null;
  departmentBudgetUsed?: number | null;
  departmentBudgetReserved?: number | null;
  costCenterId?: number | null;
  costCenterCode?: string | null;
  costCenterName?: string | null;
  wbsCodeId?: number | null;
  wbsCode?: string | null;
  wbsName?: string | null;
}

export interface IssueRequestLineInput {
  materialId: number;
  requestedQuantity: number;
  requiredDate: string | null;
  note: string | null;
}

export interface CreateIssueRequestRequest {
  warehouseId: number;
  requiredDate: string | null;
  purpose: string;
  notes: string | null;
  lines: IssueRequestLineInput[];
  costCenterId?: number | null;
  wbsCodeId?: number | null;
}

/** Sửa phiếu nháp. RowVersion để backend chặn hai người sửa đè lên nhau. */
export interface UpdateIssueRequestRequest extends CreateIssueRequestRequest {
  rowVersion: string;
}

export interface IssueRequestFilterInput {
  approvalStatus?: ApprovalStatus | null;
  fulfillmentStatus?: FulfillmentStatus | null;
  departmentId?: number | null;
  warehouseId?: number | null;
  requesterUserId?: number | null;
  fromDate?: string | null;
  toDate?: string | null;
  /** Leader or GPS — retrieves the pending approval queue for that level. */
  pendingForLevel?: 'Leader' | 'GPS' | null;

  /**
   * Lọc theo từng cột, thay cho một ô tìm kiếm gộp: ô gộp phải OR qua mọi cột
   * (kể cả sang bảng chi tiết) nên càng nhiều dữ liệu càng chậm.
   */
  requestNumber?: string | null;
  requester?: string | null;
  material?: string | null;
}
