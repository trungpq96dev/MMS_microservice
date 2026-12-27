import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { BudgetPreview } from '../models/budget.models';
import {
  CreateIssueRequestRequest,
  UpdateIssueRequestRequest,
  IssueRequestDetail,
  IssueRequestFilterInput,
  IssueRequestListItem,
} from '../models/issue-request.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class IssueRequestsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/issue-requests`;

  search(
    query: PagedQuery,
    filter: IssueRequestFilterInput = {},
  ): Observable<PagedResult<IssueRequestListItem>> {
    return this.http.get<PagedResult<IssueRequestListItem>>(this.baseUrl, {
      params: toHttpParams({ ...query, ...filter }),
    });
  }

  getById(id: number): Observable<IssueRequestDetail> {
    return this.http.get<IssueRequestDetail>(`${this.baseUrl}/${id}`);
  }

  /** Chỉ để hiển thị; quyết định thật do Backend chốt lúc Leader duyệt. */
  getBudgetPreview(id: number): Observable<BudgetPreview> {
    return this.http.get<BudgetPreview>(`${this.baseUrl}/${id}/budget-preview`);
  }

  create(request: CreateIssueRequestRequest): Observable<IssueRequestDetail> {
    return this.http.post<IssueRequestDetail>(this.baseUrl, request);
  }

  update(id: number, request: UpdateIssueRequestRequest): Observable<IssueRequestDetail> {
    return this.http.put<IssueRequestDetail>(`${this.baseUrl}/${id}`, request);
  }

  submit(id: number): Observable<IssueRequestDetail> {
    return this.http.post<IssueRequestDetail>(`${this.baseUrl}/${id}/submit`, {});
  }

  leaderApprove(id: number, comment: string | null): Observable<IssueRequestDetail> {
    return this.http.post<IssueRequestDetail>(`${this.baseUrl}/${id}/leader-approve`, { comment });
  }

  leaderReject(id: number, comment: string): Observable<IssueRequestDetail> {
    return this.http.post<IssueRequestDetail>(`${this.baseUrl}/${id}/leader-reject`, { comment });
  }

  gpsApprove(id: number, comment: string | null): Observable<IssueRequestDetail> {
    return this.http.post<IssueRequestDetail>(`${this.baseUrl}/${id}/gps-approve`, { comment });
  }

  gpsReject(id: number, comment: string): Observable<IssueRequestDetail> {
    return this.http.post<IssueRequestDetail>(`${this.baseUrl}/${id}/gps-reject`, { comment });
  }

  cancel(id: number, reason: string): Observable<IssueRequestDetail> {
    return this.http.post<IssueRequestDetail>(`${this.baseUrl}/${id}/cancel`, { reason });
  }

  deleteDraft(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}
