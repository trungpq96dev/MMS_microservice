import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { PackageItem } from '../models/inventory.models';
import {
  GoodsReceipt,
  GoodsReceiptDetail,
  GoodsReceiptSearchResult,
  PendingReceivingOrder,
  PurchaseOrder,
  PurchaseOrderListItem,
  ReceiveLooseInput,
  ReceivingBoard,
  ReceivingDiscrepancy,
  RecordReceivingDiscrepancyInput,
  SavePurchaseOrderInput,
  ScanPartInput,
  ScanReceivingPackageInput,
} from '../models/purchasing.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class PurchaseOrdersService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/purchase-orders`;

  /** Lọc theo từng cột, thay cho một ô tìm kiếm gộp. */
  search(
    query: PagedQuery & {
      status?: string | null;
      warehouseId?: number | null;
      createdByUserId?: number | null;
      poNumber?: string | null;
      supplier?: string | null;
      createdBy?: string | null;
    },
  ): Observable<PagedResult<PurchaseOrderListItem>> {
    return this.http.get<PagedResult<PurchaseOrderListItem>>(this.baseUrl, {
      params: toHttpParams(query),
    });
  }

  get(id: number): Observable<PurchaseOrder> {
    return this.http.get<PurchaseOrder>(`${this.baseUrl}/${id}`);
  }

  getPackages(id: number): Observable<PackageItem[]> {
    return this.http.get<PackageItem[]>(`${this.baseUrl}/${id}/packages`);
  }

  create(input: SavePurchaseOrderInput): Observable<PurchaseOrder> {
    return this.http.post<PurchaseOrder>(this.baseUrl, input);
  }

  /** If-Match mang rowVersion: sửa chồng lên nhau thì server trả 409. */
  update(id: number, input: SavePurchaseOrderInput, rowVersion: string): Observable<PurchaseOrder> {
    return this.http.put<PurchaseOrder>(`${this.baseUrl}/${id}`, input, {
      headers: { 'If-Match': rowVersion },
    });
  }

  submit(id: number): Observable<PurchaseOrder> {
    return this.http.post<PurchaseOrder>(`${this.baseUrl}/${id}/submit`, {});
  }

  /** Gửi nhà cung cấp và sinh QR kiện trong cùng một bước (spec 9.1). */
  send(id: number): Observable<PurchaseOrder> {
    return this.http.post<PurchaseOrder>(`${this.baseUrl}/${id}/send`, {});
  }

  /** Gửi lại email PO và danh sách mã kiện QR cho nhà cung cấp. */
  resendEmail(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/resend-email`, {});
  }

  cancel(id: number, reason: string): Observable<PurchaseOrder> {
    return this.http.post<PurchaseOrder>(`${this.baseUrl}/${id}/cancel`, { reason });
  }
}

/**
 * Mọi thao tác nhận hàng trả về toàn bộ bảng, nên màn hình chỉ cần gán lại một
 * signal thay vì tự suy ra trạng thái mới — cùng cách với picking.
 */
@Injectable({ providedIn: 'root' })
export class ReceivingService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/receiving`;
  private readonly receiptsUrl = `${environment.apiBaseUrl}/goods-receipts`;

  getPendingOrders(warehouseId?: number | null): Observable<PendingReceivingOrder[]> {
    return this.http.get<PendingReceivingOrder[]>(`${this.baseUrl}/pending-orders`, {
      params: toHttpParams({ warehouseId }),
    });
  }

  /**
   * Mỗi cột text là một tham số riêng thay cho một ô tìm kiếm gộp: ô gộp phải
   * OR qua mọi cột nên càng nhiều dữ liệu càng chậm.
   */
  searchReceipts(
    query: PagedQuery & {
      warehouseId?: number | null;
      supplierId?: number | null;
      fromUtc?: string | null;
      toUtc?: string | null;
      receipt?: string | null;
      poNumber?: string | null;
      supplier?: string | null;
      receivedBy?: string | null;
    },
  ): Observable<GoodsReceiptSearchResult> {
    return this.http.get<GoodsReceiptSearchResult>(this.receiptsUrl, {
      params: toHttpParams(query),
    });
  }

  getReceiptDetail(id: number): Observable<GoodsReceiptDetail> {
    return this.http.get<GoodsReceiptDetail>(`${this.receiptsUrl}/${id}`);
  }

  resolve(poNumber: string): Observable<ReceivingBoard> {
    return this.http.get<ReceivingBoard>(
      `${this.baseUrl}/by-number/${encodeURIComponent(poNumber)}`,
    );
  }

  getBoard(purchaseOrderId: number): Observable<ReceivingBoard> {
    return this.http.get<ReceivingBoard>(`${this.baseUrl}/${purchaseOrderId}`);
  }

  scanPackage(
    purchaseOrderId: number,
    input: ScanReceivingPackageInput,
  ): Observable<ReceivingBoard> {
    return this.http.post<ReceivingBoard>(`${this.baseUrl}/${purchaseOrderId}/scan-package`, input);
  }

  /** Quét mã vật tư: cộng một size (vật tư chia kiện) hoặc một đơn vị. */
  scanPart(purchaseOrderId: number, input: ScanPartInput): Observable<ReceivingBoard> {
    return this.http.post<ReceivingBoard>(`${this.baseUrl}/${purchaseOrderId}/scan-part`, input);
  }

  receiveLoose(purchaseOrderId: number, input: ReceiveLooseInput): Observable<ReceivingBoard> {
    return this.http.post<ReceivingBoard>(
      `${this.baseUrl}/${purchaseOrderId}/loose-quantity`,
      input,
    );
  }

  voidScan(purchaseOrderId: number, scanId: number, reason: string): Observable<ReceivingBoard> {
    return this.http.post<ReceivingBoard>(
      `${this.baseUrl}/${purchaseOrderId}/scans/${scanId}/void`,
      { reason },
    );
  }

  /** Chọn / bỏ chọn lý do nhận thiếu cho một dòng PO. */
  setLineShortageReason(
    purchaseOrderId: number,
    detailId: number,
    shortageReasonId: number | null,
  ): Observable<ReceivingBoard> {
    return this.http.post<ReceivingBoard>(
      `${this.baseUrl}/${purchaseOrderId}/lines/${detailId}/shortage-reason`,
      { shortageReasonId },
    );
  }

  /** Màn tablet nhận hàng: đặt thẳng số thực nhận cho một dòng. */
  setLineActualQuantity(
    purchaseOrderId: number,
    detailId: number,
    quantity: number,
  ): Observable<ReceivingBoard> {
    return this.http.post<ReceivingBoard>(
      `${this.baseUrl}/${purchaseOrderId}/lines/${detailId}/actual-quantity`,
      { quantity },
    );
  }

  confirm(
    purchaseOrderId: number,
    receiptDate: string | null,
    notes: string | null,
    closeShort = false,
  ): Observable<GoodsReceipt> {
    return this.http.post<GoodsReceipt>(`${this.baseUrl}/${purchaseOrderId}/confirm`, {
      receiptDate,
      notes,
      closeShort,
    });
  }

  getDiscrepancies(purchaseOrderId: number): Observable<ReceivingDiscrepancy[]> {
    return this.http.get<ReceivingDiscrepancy[]>(
      `${this.baseUrl}/${purchaseOrderId}/discrepancies`,
    );
  }

  recordDiscrepancy(
    purchaseOrderId: number,
    input: RecordReceivingDiscrepancyInput,
  ): Observable<ReceivingDiscrepancy> {
    return this.http.post<ReceivingDiscrepancy>(
      `${this.baseUrl}/${purchaseOrderId}/discrepancies`,
      input,
    );
  }
}
