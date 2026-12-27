import { PickingLine } from '../../../core/models/picking.models';

/** Trạng thái một dòng vật tư, dùng chung cho màn PC và màn tablet. */
export type PickingLineStatus = 'pending' | 'doing' | 'done' | 'short';

/** Nhãn hiển thị của từng trạng thái. Hai màn nói cùng một từ cho cùng một việc. */
export const PickingLineStatusLabel: Record<PickingLineStatus, string> = {
  done: 'Done',
  short: 'Done',
  doing: 'Picking',
  pending: 'Not started',
};

/**
 * Trần của một dòng khi gõ số thực lấy: không vượt kế hoạch, cũng không vượt
 * tồn khả dụng. Không bao giờ thấp hơn số đã lấy — nếu không, gõ lại đúng con
 * số đang có cũng bị báo lỗi.
 */
export function pickingActualLimit(line: PickingLine): number {
  return Math.max(Math.min(line.requestedQuantity, line.availableStock), line.scannedQuantity);
}

/** Dòng đã đủ hoặc đã chọn lý do thiếu → Done; đang lấy dở → Picking; chưa đụng tới → Not started. */
export function pickingLineStatus(line: PickingLine): PickingLineStatus {
  if (line.isComplete || !!line.shortageReasonId) {
    return 'done';
  }

  return line.scannedQuantity > 0 ? 'doing' : 'pending';
}
