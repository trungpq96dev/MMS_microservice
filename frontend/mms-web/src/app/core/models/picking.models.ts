import { ApprovalStatus, FulfillmentStatus } from './issue-request.models';

export type ScanType = 'Package' | 'Loose';

export type ReleaseType = 'Completed' | 'Released' | 'ForceReleased' | 'AutoReleased';

export interface PickingSession {
  id: number;
  issueRequestId: number;
  requestNumber: string;
  claimedByUserId: number;
  claimedByUserName: string;
  claimedByFullName: string;
  claimedAt: string;
  expiresAt: string;
  lastScanAt: string | null;
  releasedAt: string | null;
  releaseType: ReleaseType | null;
  releaseTypeLabel: string | null;
  releaseReason: string | null;
  /** Còn đang giữ chỗ; false nghĩa là phiên đã kết thúc. */
  isActive: boolean;
  /** Người đang đăng nhập chính là người giữ phiên này. */
  isMine: boolean;
}

export interface PickingLine {
  issueRequestDetailId: number;
  lineNumber: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  requestedQuantity: number;
  scannedQuantity: number;
  remainingQuantity: number;
  packingRequired: boolean;
  fifoRequired: boolean;
  masterMaterialSize: number;
  availableStock: number;
  nextFifoLotNumber: string | null;
  isComplete: boolean;
  /** Lý do thiếu hàng chọn từ master Shortage Reasons; null khi chưa chọn. */
  shortageReasonId: number | null;
  shortageReasonCode: string | null;
  shortageReasonName: string | null;
  shortageReasonNameVi: string | null;
  /** Đã xử lý: lấy đủ, hoặc lấy thiếu nhưng đã chọn lý do. */
  isSettled: boolean;
}

export interface PickingScan {
  id: number;
  scanId: string;
  scanType: ScanType;
  scanTypeLabel: string;
  issueRequestDetailId: number;
  materialCode: string;
  materialName: string;
  packageNumber: string | null;
  lotNumber: string | null;
  quantity: number;
  scannedByFullName: string;
  createdAt: string;
  clientScannedAt: string | null;
  isVoided: boolean;
  voidReason: string | null;
}

export interface IssueTransactionLine {
  id: number;
  issueRequestDetailId: number;
  materialCode: string;
  materialName: string;
  lotNumber: string;
  lotReceiptDate: string;
  quantity: number;
  unitCost: number;
  unitPrice: number;
  amount: number;
}

export interface IssueTransaction {
  id: number;
  transactionNumber: string;
  issueRequestId: number;
  requestNumber: string;
  warehouseCode: string;
  issuedByFullName: string;
  transactionDate: string;
  totalQuantity: number;
  totalAmount: number;
  isShortClosed: boolean;
  closingReason: string | null;
  lines: IssueTransactionLine[];
}

/** Toàn bộ màn hình lấy hàng trong một lần gọi. */
export interface PickingBoard {
  issueRequestId: number;
  requestNumber: string;
  departmentName: string;
  warehouseCode: string;
  warehouseName: string;
  purpose: string;
  approvalStatus: ApprovalStatus;
  fulfillmentStatus: FulfillmentStatus;
  session?: PickingSession;
  lines: PickingLine[];
  scans: PickingScan[];
  totalRequested: number;
  totalScanned: number;
  progressPercent: number;
  canComplete: boolean;
  /** Chốt được dù thiếu: mọi dòng thiếu đều đã chọn lý do. */
  canCloseShort: boolean;
  shortLineCount: number;
  settledShortLineCount: number;
  /** Tiền dự kiến hoàn lại ngân sách nếu chốt phiếu ngay bây giờ. */
  refundAmount: number;
  hasAnythingPicked: boolean;
  transaction?: IssueTransaction;
}

export interface ScanPackageInput {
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

export interface LooseQuantityInput {
  scanId: string;
  issueRequestDetailId: number;
  quantity: number;
  /** Kiện bị bóc ra để lấy phần lẻ; bắt buộc với vật tư chia kiện. */
  packageNumber: string | null;
  clientScannedAt: string | null;
  note: string | null;
}

/**
 * Một phiếu trong hàng chờ của màn Picking (PC).
 *
 * Khác danh sách yêu cầu xuất dùng chung ở hai chỗ quyết định việc chọn phiếu:
 * tiến độ đã lấy và người đang giữ phiếu.
 */
export interface PickingQueueItem {
  id: number;
  requestNumber: string;
  requesterFullName: string | null;
  departmentCode: string | null;
  departmentName: string | null;
  warehouseCode: string | null;
  requestDate: string;
  purpose: string;
  fulfillmentStatus: string;
  lineCount: number;
  totalRequested: number;
  totalScanned: number;
  progressPercent: number;
  shortLineCount: number;
  settledShortLineCount: number;
  claimedByUserId: number | null;
  claimedByFullName: string | null;
  sessionExpiresAt: string | null;
  /** Phiên đang mở là của chính mình: vào tiếp chứ không phải xin lại phiếu. */
  isMine: boolean;
}

/** Một dòng phẳng của màn Picking (PC): hiển thị & nhập trực tiếp trên khung view (không có tiền). */
export interface PickingDesktopLine {
  issueRequestId: number;
  requestNumber: string;
  departmentCode: string | null;
  departmentName: string | null;
  requesterFullName: string | null;
  warehouseCode: string | null;
  requestDate: string;
  planIssueDate: string;
  fulfillmentStatus: string;
  issueRequestDetailId: number;
  lineNumber: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  packingRequired: boolean;
  masterMaterialSize: number;
  availableStock: number;
  requestedQuantity: number;
  scannedQuantity: number;
  shortageReasonId: number | null;
  shortageReasonCode: string | null;
  shortageReasonName: string | null;
  claimedByUserId: number | null;
  claimedByFullName: string | null;
  sessionClaimedAt: string | null;
  sessionExpiresAt: string | null;
  pickingDateTime: string | null;
  transactionNumber: string | null;
  isClaimed: boolean;
  isMine: boolean;
  isComplete: boolean;
  isSettled: boolean;
  canEdit: boolean;
  canCompleteRequest: boolean;
  canCloseShortRequest: boolean;
}
