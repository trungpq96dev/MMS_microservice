import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  BinStock,
  InboundDailyMatrix,
  InboundStockBoard,
  InventoryBalance,
  InventoryDailyReconciliation,
  InventoryDailyReconciliationFilter,
  InventoryLedgerEntry,
  InventoryLot,
  InventoryReconciliation,
  OutboundDailyMatrix,
  OutboundDailyMatrixFilter,
  OutboundStockBoard,
  PackageItem,
  StockMovementFilter,
} from '../models/inventory.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class InventoryService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/inventory`;

  searchBalances(
    query: PagedQuery,
    filter: { materialId?: number; warehouseId?: number; belowMinOnly?: boolean } = {},
  ): Observable<PagedResult<InventoryBalance>> {
    return this.http.get<PagedResult<InventoryBalance>>(`${this.baseUrl}/balances`, {
      params: toHttpParams({ ...query, ...filter }),
    });
  }

  getLots(materialId: number, warehouseId: number): Observable<InventoryLot[]> {
    return this.http.get<InventoryLot[]>(`${this.baseUrl}/lots`, {
      params: toHttpParams({ materialId, warehouseId }),
    });
  }

  searchLedger(
    query: PagedQuery,
    filter: { materialId?: number; warehouseId?: number; transactionType?: string } = {},
  ): Observable<PagedResult<InventoryLedgerEntry>> {
    return this.http.get<PagedResult<InventoryLedgerEntry>>(`${this.baseUrl}/ledger`, {
      params: toHttpParams({ ...query, ...filter }),
    });
  }

  reconcile(warehouseId?: number): Observable<InventoryReconciliation[]> {
    return this.http.get<InventoryReconciliation[]>(`${this.baseUrl}/reconciliation`, {
      params: toHttpParams({ warehouseId }),
    });
  }

  searchPackages(
    query: PagedQuery,
    filter: { materialId?: number; warehouseId?: number; status?: string } = {},
  ): Observable<PagedResult<PackageItem>> {
    return this.http.get<PagedResult<PackageItem>>(`${this.baseUrl}/packages`, {
      params: toHttpParams({ ...query, ...filter }),
    });
  }

  /** Tồn theo vị trí lưu (spec 10.1, 15.1). */
  getStockByBin(warehouseId?: number, materialId?: number): Observable<BinStock[]> {
    return this.http.get<BinStock[]>(`${this.baseUrl}/stock-by-bin`, {
      params: toHttpParams({ warehouseId, materialId }),
    });
  }

  /** Stock nhập kho: KPI, tổng hợp nhập theo vật tư × kho, nhật ký nhập, phiếu nhận PO & kiện chờ về. */
  getInboundStock(
    query: PagedQuery,
    filter: StockMovementFilter = {},
  ): Observable<InboundStockBoard> {
    return this.http.get<InboundStockBoard>(`${this.baseUrl}/stock-inbound`, {
      params: toHttpParams({ ...query, ...filter }),
    });
  }

  /** Stock xuất kho: KPI, tổng hợp xuất theo vật tư × kho, nhật ký xuất & phiếu xuất kho. */
  getOutboundStock(
    query: PagedQuery,
    filter: StockMovementFilter = {},
  ): Observable<OutboundStockBoard> {
    return this.http.get<OutboundStockBoard>(`${this.baseUrl}/stock-outbound`, {
      params: toHttpParams({ ...query, ...filter }),
    });
  }

  /** Ma trận xuất kho theo ngày trong kỳ: cột Out & Stock còn lại mỗi ngày (chỉ các ngày có dữ liệu, không có tiền). */
  getOutboundDailyMatrix(filter: OutboundDailyMatrixFilter = {}): Observable<OutboundDailyMatrix> {
    return this.http.get<OutboundDailyMatrix>(`${this.baseUrl}/stock-outbound/daily-matrix`, {
      params: toHttpParams({ ...filter }),
    });
  }

  /** Ma trận nhập kho theo ngày trong kỳ: cột In & Stock còn lại mỗi ngày (không có tiền). */
  getInboundDailyMatrix(filter: OutboundDailyMatrixFilter = {}): Observable<InboundDailyMatrix> {
    return this.http.get<InboundDailyMatrix>(`${this.baseUrl}/stock-inbound/daily-matrix`, {
      params: toHttpParams({ ...filter }),
    });
  }

  /** Ma trận đối soát tồn kho đầu kỳ -> (In / Out) theo ngày -> Total In / Total Out / Cuối kỳ. */
  getDailyReconciliation(
    filter: InventoryDailyReconciliationFilter = {},
  ): Observable<InventoryDailyReconciliation> {
    return this.http.get<InventoryDailyReconciliation>(`${this.baseUrl}/daily-reconciliation`, {
      params: toHttpParams({ ...filter }),
    });
  }

  /** Xuất file Excel (.xlsx) định dạng đẹp cho bảng đối soát tồn kho theo ngày. */
  exportDailyReconciliationExcel(
    filter: InventoryDailyReconciliationFilter & { warehouseLabel?: string | null } = {},
  ): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/daily-reconciliation/export`, {
      params: toHttpParams({ ...filter }),
      responseType: 'blob',
    });
  }
}
