import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuditLog, AuditLogFilter } from '../models/audit.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class AuditLogsService {
  private readonly http = inject(HttpClient);

  search(query: PagedQuery, filter: AuditLogFilter): Observable<PagedResult<AuditLog>> {
    return this.http.get<PagedResult<AuditLog>>(`${environment.apiBaseUrl}/audit-logs`, {
      params: toHttpParams({ ...query, ...filter }),
    });
  }
}
