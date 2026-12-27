
export type InboundRequestType =
  | 'ReturnFromProduction'
  | 'Sample'
  | 'EmergencyPurchase'
  | 'PurchaseOrder'
  | 'Other';

export type InboundWorkflowStatus =
  | 'Draft'
  | 'Submitted'
  | 'Sent'
  | 'PartiallyReceived'
  | 'Completed'
  | 'Cancelled'
  | 'CancelRequested';

export const InboundStatusOptions: { value: InboundWorkflowStatus; label: string }[] = [
  { value: 'Draft', label: 'Requested' },
  { value: 'Submitted', label: 'Submitted' },
  { value: 'Sent', label: 'Sent to Supplier' },
  { value: 'PartiallyReceived', label: 'Partially Received' },
  { value: 'Completed', label: 'Completed' },
  { value: 'Cancelled', label: 'Cancelled' },
  { value: 'CancelRequested', label: 'Cancelling' },
];

export interface InboundRequestListItem {
  id: number;
  requestNumber: string;
  inboundType: InboundRequestType;
  inboundTypeLabel: string;
  requesterUserId: number;
  requesterFullName: string;
  departmentId: number;
  departmentCode: string;
  departmentName: string;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  supplierId?: number | null;
  supplierCode?: string | null;
  supplierName: string | null;
  purchaseOrderId?: number | null;
  referencePoNumber: string | null;
  requestDate: string;
  expectedDate: string | null;
  purpose: string;
  approvalStatus: InboundWorkflowStatus;
  approvalStatusLabel: string;
  receivingStatus: 'NotStarted' | 'PartiallyReceived' | 'Completed';
  receivingStatusLabel: string;
  totalQuantity: number;
  totalReceivedQuantity?: number;
  totalAmount: number;
  lineCount: number;
  completedAt: string | null;
}

export interface InboundRequestLine {
  id: number;
  lineNumber: number;
  materialId: number;
  materialCode: string;
  materialName: string;
  uomCode: string;
  categoryName?: string | null;
  materialExpiryDate?: string | null;
  warehouseId?: number;
  warehouseCode?: string | null;
  warehouseName?: string | null;
  binId?: number | null;
  binCode?: string | null;
  binName?: string | null;
  requestedQuantity: number;
  receivedQuantity: number;
  rejectedQuantity?: number;
  damagedQuantity?: number;
  unitCost: number;
  lineAmount: number;
  packingRequired: boolean;
  masterMaterialSize: number;
  lotId: number | null;
  lotNumber: string | null;
  /** Lý do nhận thiếu chọn từ master Shortage Reasons; null khi chưa chọn. */
  shortageReasonId?: number | null;
  shortageReasonCode?: string | null;
  shortageReasonName?: string | null;
  shortageReasonNameVi?: string | null;
  note: string | null;
}

export interface InboundApproval {
  id: number;
  approvalLevel: 'Leader' | 'GPS';
  approverUserName: string;
  decision: 'Approved' | 'Rejected';
  comment: string | null;
  createdAt: string;
}

export interface InboundRequestDetail {
  id: number;
  requestNumber: string;
  inboundType: InboundRequestType;
  inboundTypeLabel: string;
  requesterUserId: number;
  requesterFullName: string;
  departmentId: number;
  departmentCode: string;
  departmentName: string;
  warehouseId: number;
  warehouseCode: string;
  warehouseName: string;
  binId: number | null;
  binCode: string | null;
  binName?: string | null;
  supplierId: number | null;
  supplierCode: string | null;
  supplierName: string | null;
  supplierContactName?: string | null;
  supplierPhone?: string | null;
  supplierEmail?: string | null;
  purchaseOrderId?: number | null;
  referencePoNumber: string | null;
  requestDate: string;
  expectedDate: string | null;
  purpose: string;
  notes: string | null;
  approvalStatus: InboundWorkflowStatus;
  approvalStatusLabel: string;
  receivingStatus: 'NotStarted' | 'PartiallyReceived' | 'Completed';
  receivingStatusLabel: string;
  totalQuantity: number;
  totalReceivedQuantity?: number;
  totalAmount: number;
  submittedAt: string | null;
  sentAt?: string | null;
  sentByFullName?: string | null;
  completedAt: string | null;
  receivedByFullName: string | null;
  closingReason: string | null;
  createdAt: string;
  lines: InboundRequestLine[];
  approvals: InboundApproval[];
}

export interface SaveInboundRequestInput {
  inboundType?: InboundRequestType | null;
  warehouseId?: number | null;
  binId?: number | null;
  supplierId: number | null;
  purchaseOrderId?: number | null;
  referencePoNumber?: string | null;
  expectedDate: string | null;
  purpose?: string | null;
  notes?: string | null;
  lines: {
    materialId: number;
    requestedQuantity: number;
    unitCost: number | null;
    note: string | null;
  }[];
}
