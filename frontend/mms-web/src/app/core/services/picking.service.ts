import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  LooseQuantityInput,
  PickingBoard,
  PickingDesktopLine,
  PickingQueueItem,
  ScanPackageInput,
  ScanPartInput,
} from '../models/picking.models';

/**
 * Mọi thao tác lấy hàng trả về toàn bộ bảng picking, nên màn hình chỉ cần gán
 * lại một signal sau mỗi lần gọi thay vì tự suy ra trạng thái mới.
 */
@Injectable({ providedIn: 'root' })
export class PickingService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/picking`;

  /**
   * Hàng chờ lấy hàng của màn PC: phiếu đã GPS duyệt, chưa xuất xong, kèm tiến
   * độ và người đang giữ.
   */
  queue(): Observable<PickingQueueItem[]> {
    return this.http.get<PickingQueueItem[]>(`${this.baseUrl}/queue`);
  }

  /** Danh sách phẳng từng dòng vật tư (Pending: chưa xuất, Issued: đã xuất) cho màn Picking (PC). */
  desktopLines(mode: 'Pending' | 'Issued' = 'Pending'): Observable<PickingDesktopLine[]> {
    return this.http.get<PickingDesktopLine[]>(`${this.baseUrl}/desktop-lines`, {
      params: { mode },
    });
  }

  /** Quét Request QR: xem yêu cầu nào, ai đang giữ. Chưa giữ chỗ. */
  resolve(requestNumber: string): Observable<PickingBoard> {
    return this.http.get<PickingBoard>(`${this.baseUrl}/resolve/${encodeURIComponent(requestNumber)}`);
  }

  getBoard(requestId: number): Observable<PickingBoard> {
    return this.http.get<PickingBoard>(`${this.baseUrl}/${requestId}`);
  }

  claim(requestNumber: string): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(`${this.baseUrl}/claim`, { requestNumber });
  }

  release(requestId: number, reason: string | null): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(`${this.baseUrl}/${requestId}/release`, { reason });
  }

  forceRelease(requestId: number, reason: string): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(`${this.baseUrl}/${requestId}/force-release`, { reason });
  }

  scanPackage(requestId: number, input: ScanPackageInput): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(`${this.baseUrl}/${requestId}/scan-package`, input);
  }

  /** Quét mã vật tư: cộng một size (vật tư chia kiện) hoặc một đơn vị. */
  scanPart(requestId: number, input: ScanPartInput): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(`${this.baseUrl}/${requestId}/scan-part`, input);
  }

  addLoose(requestId: number, input: LooseQuantityInput): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(`${this.baseUrl}/${requestId}/loose-quantity`, input);
  }

  voidScan(requestId: number, scanId: number, reason: string): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(`${this.baseUrl}/${requestId}/scans/${scanId}/void`, {
      reason,
    });
  }

  /**
   * Chọn / bỏ chọn lý do thiếu hàng cho một dòng. Backend lưu ngay nên màn PC
   * đang mở cùng phiếu nhận được qua SignalR.
   */
  setLineShortageReason(
    requestId: number,
    detailId: number,
    shortageReasonId: number | null,
  ): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(
      `${this.baseUrl}/${requestId}/lines/${detailId}/shortage-reason`,
      { shortageReasonId },
    );
  }

  /**
   * Màn tablet: đặt thẳng số thực đã lấy cho một dòng. Backend tự quy ra kiện
   * nguyên theo FIFO cộng phần lẻ, nên ở đây chỉ cần con số.
   */
  setLineActualQuantity(
    requestId: number,
    detailId: number,
    quantity: number,
  ): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(
      `${this.baseUrl}/${requestId}/lines/${detailId}/actual-quantity`,
      { quantity },
    );
  }

  complete(requestId: number, closeShort: boolean, reason: string | null): Observable<PickingBoard> {
    return this.http.post<PickingBoard>(`${this.baseUrl}/${requestId}/complete`, {
      closeShort,
      reason,
    });
  }
}
