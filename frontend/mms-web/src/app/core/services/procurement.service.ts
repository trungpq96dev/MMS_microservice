import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagedQuery, PagedResult } from '../models/paging.models';
import {
  LowStockSuggestion,
  MonthlyPlanDetail,
  MonthlyPlanItemInput,
  MonthlyPlanListItem,
  MonthlyPlanSuggestion,
  PurchaseRequestDetail,
  PurchaseRequestListItem,
  SavePurchaseRequestInput,
} from '../models/procurement.models';
import { PurchaseOrder } from '../models/purchasing.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class PurchaseRequestsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/purchase-requests`;

  /** Lọc theo từng cột, thay cho một ô tìm kiếm gộp. */
  search(
    query: PagedQuery & {
      status?: string | null;
      warehouseId?: number | null;
      requesterUserId?: number | null;
      prNumber?: string | null;
      purpose?: string | null;
      requester?: string | null;
    },
  ): Observable<PagedResult<PurchaseRequestListItem>> {
    return this.http.get<PagedResult<PurchaseRequestListItem>>(this.baseUrl, {
      params: toHttpParams(query),
    });
  }

  get(id: number): Observable<PurchaseRequestDetail> {
    return this.http.get<PurchaseRequestDetail>(`${this.baseUrl}/${id}`);
  }

  getLowStockSuggestions(warehouseId: number): Observable<LowStockSuggestion[]> {
    return this.http.get<LowStockSuggestion[]>(`${this.baseUrl}/low-stock-suggestions`, {
      params: toHttpParams({ warehouseId }),
    });
  }

  create(input: SavePurchaseRequestInput): Observable<PurchaseRequestDetail> {
    return this.http.post<PurchaseRequestDetail>(this.baseUrl, input);
  }

  update(id: number, input: SavePurchaseRequestInput): Observable<PurchaseRequestDetail> {
    return this.http.put<PurchaseRequestDetail>(`${this.baseUrl}/${id}`, input);
  }

  submit(id: number): Observable<PurchaseRequestDetail> {
    return this.http.post<PurchaseRequestDetail>(`${this.baseUrl}/${id}/submit`, {});
  }

  approve(id: number): Observable<PurchaseRequestDetail> {
    return this.http.post<PurchaseRequestDetail>(`${this.baseUrl}/${id}/approve`, {});
  }

  reject(id: number, reason: string): Observable<PurchaseRequestDetail> {
    return this.http.post<PurchaseRequestDetail>(`${this.baseUrl}/${id}/reject`, { reason });
  }

  cancel(id: number): Observable<PurchaseRequestDetail> {
    return this.http.post<PurchaseRequestDetail>(`${this.baseUrl}/${id}/cancel`, {});
  }

  convertToPo(
    id: number,
    input: { defaultSupplierId: number | null; expectedDate: string | null; autoSubmit: boolean },
  ): Observable<PurchaseOrder[]> {
    return this.http.post<PurchaseOrder[]>(`${this.baseUrl}/${id}/convert-to-po`, input);
  }
}

@Injectable({ providedIn: 'root' })
export class PoMonthService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/po-month`;

  search(filter: {
    year?: number | null;
    month?: number | null;
    warehouseId?: number | null;
    status?: string | null;
  }): Observable<MonthlyPlanListItem[]> {
    return this.http.get<MonthlyPlanListItem[]>(this.baseUrl, { params: toHttpParams(filter) });
  }

  get(id: number): Observable<MonthlyPlanDetail> {
    return this.http.get<MonthlyPlanDetail>(`${this.baseUrl}/${id}`);
  }

  suggest(warehouseId: number): Observable<MonthlyPlanSuggestion[]> {
    return this.http.get<MonthlyPlanSuggestion[]>(`${this.baseUrl}/suggestions`, {
      params: toHttpParams({ warehouseId }),
    });
  }

  create(input: {
    planYear: number;
    planMonth: number;
    warehouseId: number;
    notes: string | null;
    items: MonthlyPlanItemInput[];
  }): Observable<MonthlyPlanDetail> {
    return this.http.post<MonthlyPlanDetail>(this.baseUrl, input);
  }

  update(
    id: number,
    input: { notes: string | null; items: MonthlyPlanItemInput[] },
  ): Observable<MonthlyPlanDetail> {
    return this.http.put<MonthlyPlanDetail>(`${this.baseUrl}/${id}`, input);
  }

  submit(id: number): Observable<MonthlyPlanDetail> {
    return this.http.post<MonthlyPlanDetail>(`${this.baseUrl}/${id}/submit`, {});
  }

  approve(id: number): Observable<MonthlyPlanDetail> {
    return this.http.post<MonthlyPlanDetail>(`${this.baseUrl}/${id}/approve`, {});
  }

  close(id: number): Observable<MonthlyPlanDetail> {
    return this.http.post<MonthlyPlanDetail>(`${this.baseUrl}/${id}/close`, {});
  }

  createPurchaseOrders(
    id: number,
    input: { planItemIds: number[] | null; expectedDate: string | null; autoSubmit: boolean },
  ): Observable<PurchaseOrder[]> {
    return this.http.post<PurchaseOrder[]>(`${this.baseUrl}/${id}/create-purchase-orders`, input);
  }

  generateInboundRequests(
    id: number,
    input: { planItemIds: number[] | null; expectedDate: string | null; autoSubmit: boolean },
  ): Observable<{ id: number; requestNumber: string }[]> {
    return this.http.post<{ id: number; requestNumber: string }[]>(
      `${this.baseUrl}/${id}/generate-inbound-requests`,
      input,
    );
  }
}
