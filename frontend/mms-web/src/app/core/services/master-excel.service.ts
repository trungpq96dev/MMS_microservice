import { HttpClient, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export type MasterExcelEntity =
  | 'materials'
  | 'categories'
  | 'uoms'
  | 'suppliers'
  | 'warehouses'
  | 'departments'
  | 'users'
  | 'roles';

export interface MasterImportRowError {
  rowNumber: number;
  key: string | null;
  message: string;
}

export interface MasterImportResult {
  entity: string;
  totalRows: number;
  createdCount: number;
  updatedCount: number;
  failedCount: number;
  errors: MasterImportRowError[];
  importBatchId?: string;
  affectedRows?: number;
}

@Injectable({ providedIn: 'root' })
export class MasterExcelService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/master-excel`;

  export(entity: MasterExcelEntity): Observable<HttpResponse<Blob>> {
    return this.http.get(`${this.baseUrl}/${entity}/export`, {
      responseType: 'blob',
      observe: 'response',
    });
  }

  import(entity: MasterExcelEntity, file: File): Observable<MasterImportResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<MasterImportResult>(`${this.baseUrl}/${entity}/import`, form);
  }
}
