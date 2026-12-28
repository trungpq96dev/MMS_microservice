import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AdjustBudgetRequest,
  BudgetAllocation,
  BudgetReconciliation,
  BudgetTopUpRequestInput,
  BudgetTopUpRequestResult,
  BudgetTransaction,
  CostCenterItem,
  CreateWbsCodeRequest,
  DepartmentBudget,
  MonthlyBudgetCheckRow,
  OpenBudgetPeriodRequest,
  WbsCodeItem,
  WbsUsageTraceRow,
} from '../models/budget.models';
import { BudgetPeriod } from '../models/master-data.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class BudgetsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/budgets`;

  getPeriods(): Observable<BudgetPeriod[]> {
    return this.http.get<BudgetPeriod[]>(`${this.baseUrl}/periods`);
  }

  getCurrentPeriod(): Observable<BudgetPeriod> {
    return this.http.get<BudgetPeriod>(`${this.baseUrl}/periods/current`);
  }

  openPeriod(request: OpenBudgetPeriodRequest): Observable<BudgetPeriod> {
    return this.http.post<BudgetPeriod>(`${this.baseUrl}/periods`, request);
  }

  /** Cấp ngân sách cho phòng còn thiếu trong kỳ đã mở. */
  allocate(periodId: number, allocations: BudgetAllocation[]): Observable<BudgetPeriod> {
    return this.http.post<BudgetPeriod>(`${this.baseUrl}/periods/${periodId}/allocations`, { allocations });
  }

  search(
    query: PagedQuery,
    filters: { periodId?: number | null; departmentId?: number | null } = {},
  ): Observable<PagedResult<DepartmentBudget>> {
    return this.http.get<PagedResult<DepartmentBudget>>(this.baseUrl, {
      params: toHttpParams({ ...query, ...filters }),
    });
  }

  getTransactions(
    departmentId: number,
    periodId: number,
    query: PagedQuery,
    type?: string | null,
  ): Observable<PagedResult<BudgetTransaction>> {
    return this.http.get<PagedResult<BudgetTransaction>>(
      `${this.baseUrl}/${departmentId}/periods/${periodId}/transactions`,
      { params: toHttpParams({ ...query, type }) },
    );
  }

  /** Mọi dòng phải isMatched = true; đây là tiêu chí nghiệm thu Phase 2. */
  reconcile(periodId?: number | null): Observable<BudgetReconciliation[]> {
    return this.http.get<BudgetReconciliation[]>(`${this.baseUrl}/reconciliation`, {
      params: toHttpParams({ periodId }),
    });
  }

  adjust(request: AdjustBudgetRequest): Observable<DepartmentBudget> {
    return this.http.post<DepartmentBudget>(`${this.baseUrl}/adjustments`, request);
  }

  getMonthlyCheck(filters: {
    month?: string | null;
    departmentId?: number | null;
    q?: string | null;
  } = {}): Observable<MonthlyBudgetCheckRow[]> {
    return this.http.get<MonthlyBudgetCheckRow[]>(`${this.baseUrl}/monthly-check`, {
      params: toHttpParams(filters),
    });
  }

  getWbsUsage(filters: {
    month?: string | null;
    departmentId?: number | null;
    costCenterCode?: string | null;
    wbsCode?: string | null;
    requestNumber?: string | null;
    material?: string | null;
  } = {}): Observable<WbsUsageTraceRow[]> {
    return this.http.get<WbsUsageTraceRow[]>(`${this.baseUrl}/wbs-usage`, {
      params: toHttpParams(filters),
    });
  }

  getCostCenters(departmentId?: number | null): Observable<CostCenterItem[]> {
    return this.http.get<CostCenterItem[]>(`${this.baseUrl}/cost-centers`, {
      params: toHttpParams({ departmentId }),
    });
  }

  getWbsCodes(departmentId?: number | null, costCenterId?: number | null): Observable<WbsCodeItem[]> {
    return this.http.get<WbsCodeItem[]>(`${this.baseUrl}/wbs-codes`, {
      params: toHttpParams({ departmentId, costCenterId }),
    });
  }

  createWbsCode(request: CreateWbsCodeRequest): Observable<WbsCodeItem> {
    return this.http.post<WbsCodeItem>(`${this.baseUrl}/wbs-codes`, request);
  }

  requestTopUp(request: BudgetTopUpRequestInput): Observable<BudgetTopUpRequestResult> {
    return this.http.post<BudgetTopUpRequestResult>(`${this.baseUrl}/topup-request`, request);
  }
}
