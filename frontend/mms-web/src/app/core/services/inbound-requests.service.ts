import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  InboundRequestDetail,
  InboundRequestListItem,
  SaveInboundRequestInput,
} from '../models/inbound-request.models';
import { PackageItem } from '../models/inventory.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class InboundRequestsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/inbound-requests`;

  search(
    query: PagedQuery & {
      approvalStatus?: string | null;
      receivingStatus?: string | null;
      inboundType?: string | null;
      warehouseId?: number | null;
      supplierId?: number | null;
      fromDate?: string | null;
      toDate?: string | null;
      requesterUserId?: number | null;
      /** Lọc theo từng cột, thay cho một ô tìm kiếm gộp. */
      requestNumber?: string | null;
      poNumber?: string | null;
      createdBy?: string | null;
      material?: string | null;
    },
  ): Observable<PagedResult<InboundRequestListItem>> {
    return this.http.get<PagedResult<InboundRequestListItem>>(this.baseUrl, {
      params: toHttpParams(query),
    });
  }

  get(id: number): Observable<InboundRequestDetail> {
    return this.http.get<InboundRequestDetail>(`${this.baseUrl}/${id}`);
  }

  getPackages(id: number): Observable<PackageItem[]> {
    return this.http.get<PackageItem[]>(`${this.baseUrl}/${id}/packages`);
  }

  create(input: SaveInboundRequestInput): Observable<InboundRequestDetail> {
    return this.http.post<InboundRequestDetail>(this.baseUrl, input);
  }

  update(id: number, input: SaveInboundRequestInput): Observable<InboundRequestDetail> {
    return this.http.put<InboundRequestDetail>(`${this.baseUrl}/${id}`, input);
  }

  submit(id: number): Observable<InboundRequestDetail> {
    return this.http.post<InboundRequestDetail>(`${this.baseUrl}/${id}/submit`, {});
  }

  send(id: number): Observable<InboundRequestDetail> {
    return this.http.post<InboundRequestDetail>(`${this.baseUrl}/${id}/send`, {});
  }

  cancel(id: number, comment: string | null): Observable<InboundRequestDetail> {
    return this.http.post<InboundRequestDetail>(`${this.baseUrl}/${id}/cancel`, { comment });
  }

  confirmReceive(
    id: number,
    input: {
      receiptDate: string | null;
      binId: number | null;
      notes: string | null;
      lines: {
        detailId: number;
        receivedQuantity: number;
        rejectedQuantity?: number;
        damagedQuantity?: number;
        discrepancyReason?: string | null;
        shortageReasonId?: number | null;
      }[] | null;
      /** Đóng phiếu dù thiếu; mọi dòng thiếu phải có lý do. */
      closeShort?: boolean;
    },
  ): Observable<InboundRequestDetail> {
    return this.http.post<InboundRequestDetail>(`${this.baseUrl}/${id}/receive`, input);
  }
}
