import { HttpClient, HttpParams, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface IssueApprovalRule {
  id: number;
  ruleName: string;
  departmentId: number | null;
  departmentCode: string | null;
  departmentName: string | null;
  requesterUserId: number | null;
  requesterUserName: string | null;
  requesterFullName: string | null;
  requesterEmail: string | null;
  requesterPhone: string | null;
  requesterJobTitle: string | null;
  leaderApproverUserId: number;
  leaderUserName: string;
  leaderFullName: string;
  leaderEmail: string | null;
  leaderPhone: string | null;
  backupLeaderUserId: number | null;
  backupLeaderUserName: string | null;
  backupLeaderFullName: string | null;
  backupLeaderEmail: string | null;
  backupLeaderPhone: string | null;
  gpsApproverUserId: number | null;
  gpsUserName: string | null;
  gpsFullName: string | null;
  gpsEmail: string | null;
  gpsPhone: string | null;
  ccEmails: string | null;
  priority: number;
  isActive: boolean;
  note: string | null;
  createdAt: string;
  updatedAt: string | null;
}

export interface SaveIssueApprovalRuleRequest {
  ruleName: string;
  departmentId: number | null;
  requesterUserId: number | null;
  requesterJobTitle: string | null;
  leaderApproverUserId: number;
  leaderEmail: string | null;
  leaderPhone: string | null;
  backupLeaderUserId: number | null;
  backupLeaderEmail: string | null;
  backupLeaderPhone: string | null;
  gpsApproverUserId: number | null;
  gpsEmail: string | null;
  gpsPhone: string | null;
  ccEmails: string | null;
  priority: number;
  isActive: boolean;
  note: string | null;
}

export interface ResolvedApprover {
  ruleId: number | null;
  ruleName: string | null;
  leaderApproverUserId: number | null;
  leaderUserName: string | null;
  leaderFullName: string | null;
  leaderEmail: string | null;
  leaderPhone: string | null;
  backupLeaderUserId: number | null;
  backupLeaderUserName: string | null;
  backupLeaderFullName: string | null;
  backupLeaderEmail: string | null;
  backupLeaderPhone: string | null;
  gpsApproverUserId: number | null;
  gpsUserName: string | null;
  gpsFullName: string | null;
  gpsEmail: string | null;
  gpsPhone: string | null;
  ccEmails: string | null;
  source: string;
}

/**
 * Bộ lọc của màn Ma trận duyệt: mỗi trường là một cột trên bảng. Không còn ô
 * tìm kiếm gộp, vì gõ một chữ vào đó không nói được đang hỏi về ai.
 */
export interface IssueApprovalRuleFilter {
  departmentId?: number | null;
  isActive?: boolean | null;
  ruleName?: string | null;
  scope?: string | null;
  requester?: string | null;
  requesterEmail?: string | null;
  requesterPhone?: string | null;
  leader?: string | null;
  leaderEmail?: string | null;
  leaderPhone?: string | null;
  backup?: string | null;
  backupEmail?: string | null;
  backupPhone?: string | null;
  gps?: string | null;
  gpsEmail?: string | null;
  gpsPhone?: string | null;
  cc?: string | null;
}

/** Ô lọc rỗng thì không gửi lên, để URL chỉ mang điều kiện thật. */
function toParams(filter?: IssueApprovalRuleFilter): HttpParams {
  let params = new HttpParams();
  if (!filter) {
    return params;
  }

  for (const [key, value] of Object.entries(filter)) {
    if (value === null || value === undefined) {
      continue;
    }
    const text = typeof value === 'string' ? value.trim() : String(value);
    if (text) {
      params = params.set(key, text);
    }
  }

  return params;
}

@Injectable({ providedIn: 'root' })
export class IssueApprovalRulesService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/issue-approval-rules`;

  search(filter?: IssueApprovalRuleFilter): Observable<IssueApprovalRule[]> {
    return this.http.get<IssueApprovalRule[]>(this.baseUrl, {
      params: toParams(filter),
    });
  }

  /** Xuất Excel đúng bộ lọc đang hiện, để file tải về khớp màn hình. */
  export(filter?: IssueApprovalRuleFilter): Observable<HttpResponse<Blob>> {
    return this.http.get(`${this.baseUrl}/export`, {
      params: toParams(filter),
      responseType: 'blob',
      observe: 'response',
    });
  }

  resolveForMe(userId?: number): Observable<ResolvedApprover> {
    let params = new HttpParams();
    if (userId) params = params.set('userId', userId);
    return this.http.get<ResolvedApprover>(`${this.baseUrl}/resolve`, { params });
  }

  create(request: SaveIssueApprovalRuleRequest): Observable<IssueApprovalRule> {
    return this.http.post<IssueApprovalRule>(this.baseUrl, request);
  }

  update(id: number, request: SaveIssueApprovalRuleRequest): Observable<IssueApprovalRule> {
    return this.http.put<IssueApprovalRule>(`${this.baseUrl}/${id}`, request);
  }

  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}
