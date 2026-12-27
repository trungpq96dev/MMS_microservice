import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagedQuery, PagedResult } from '../models/paging.models';
import {
  AccountingAdjustment,
  CreateAdjustmentRequest,
  CreatePeriodRequest,
  FiscalPeriod,
  FiscalPeriodHistory,
  ReconciliationSummary,
  SapImportBatch,
  SapImportDetail,
  SapImportResult,
} from '../models/sap.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class SapService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/sap`;

  // --- kỳ kế toán ---

  getPeriods(): Observable<FiscalPeriod[]> {
    return this.http.get<FiscalPeriod[]>(`${this.baseUrl}/periods`);
  }

  createPeriod(input: CreatePeriodRequest): Observable<FiscalPeriod> {
    return this.http.post<FiscalPeriod>(`${this.baseUrl}/periods`, input);
  }

  closePeriod(periodId: number, note: string | null): Observable<FiscalPeriod> {
    return this.http.post<FiscalPeriod>(`${this.baseUrl}/periods/${periodId}/close`, { note });
  }

  reopenPeriod(periodId: number, reason: string): Observable<FiscalPeriod> {
    return this.http.post<FiscalPeriod>(`${this.baseUrl}/periods/${periodId}/reopen`, { reason });
  }

  getPeriodHistories(fiscalPeriodId?: number | null): Observable<FiscalPeriodHistory[]> {
    return this.http.get<FiscalPeriodHistory[]>(`${this.baseUrl}/periods/histories`, {
      params: toHttpParams({ fiscalPeriodId }),
    });
  }

  // --- lô nạp ---

  searchBatches(
    query: PagedQuery & { fiscalPeriodId?: number | null },
  ): Observable<PagedResult<SapImportBatch>> {
    return this.http.get<PagedResult<SapImportBatch>>(`${this.baseUrl}/batches`, {
      params: toHttpParams(query),
    });
  }

  getBatch(batchId: number): Observable<SapImportResult> {
    return this.http.get<SapImportResult>(`${this.baseUrl}/batches/${batchId}`);
  }

  getRows(batchId: number, onlyInvalid?: boolean): Observable<SapImportDetail[]> {
    return this.http.get<SapImportDetail[]>(`${this.baseUrl}/batches/${batchId}/rows`, {
      params: toHttpParams({ onlyInvalid }),
    });
  }

  /**
   * Gửi file lên dạng multipart. Không đọc nội dung file ở phía trình duyệt:
   * việc kiểm dữ liệu thuộc về Backend, và một bản kiểm ở Frontend chỉ tạo ra
   * nguồn sự thật thứ hai để lệch nhau sau này.
   */
  import(file: File, periodCode: string | null, notes: string | null): Observable<SapImportResult> {
    const form = new FormData();
    form.append('file', file, file.name);

    if (periodCode) {
      form.append('periodCode', periodCode);
    }

    if (notes) {
      form.append('notes', notes);
    }

    return this.http.post<SapImportResult>(`${this.baseUrl}/import`, form);
  }

  // --- đối chiếu ---

  reconcile(batchId: number): Observable<ReconciliationSummary> {
    return this.http.post<ReconciliationSummary>(
      `${this.baseUrl}/batches/${batchId}/reconcile`,
      {},
    );
  }

  getReconciliation(batchId: number, runNumber?: number): Observable<ReconciliationSummary> {
    return this.http.get<ReconciliationSummary>(
      `${this.baseUrl}/batches/${batchId}/reconciliation`,
      { params: toHttpParams({ runNumber }) },
    );
  }

  // --- điều chỉnh ---

  getAdjustments(batchId: number): Observable<AccountingAdjustment[]> {
    return this.http.get<AccountingAdjustment[]>(`${this.baseUrl}/batches/${batchId}/adjustments`);
  }

  createAdjustment(
    batchId: number,
    input: CreateAdjustmentRequest,
  ): Observable<AccountingAdjustment> {
    return this.http.post<AccountingAdjustment>(
      `${this.baseUrl}/batches/${batchId}/adjustments`,
      input,
    );
  }

  // --- xuất file ---

  export(batchId: number): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/batches/${batchId}/export`, {
      responseType: 'blob',
    });
  }
}
