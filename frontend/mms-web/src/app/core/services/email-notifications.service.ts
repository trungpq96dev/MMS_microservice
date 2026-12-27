import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  EmailFilterInput,
  EmailNotification,
  EmailNotificationDetail,
  EmailStatusCount,
} from '../models/email.models';
import { PagedQuery, PagedResult } from '../models/paging.models';
import { toHttpParams } from './http-params';

@Injectable({ providedIn: 'root' })
export class EmailNotificationsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/email-notifications`;

  search(
    query: PagedQuery,
    filter: EmailFilterInput = {},
  ): Observable<PagedResult<EmailNotification>> {
    return this.http.get<PagedResult<EmailNotification>>(this.baseUrl, {
      params: toHttpParams({ ...query, ...filter }),
    });
  }

  getSummary(): Observable<EmailStatusCount[]> {
    return this.http.get<EmailStatusCount[]>(`${this.baseUrl}/summary`);
  }

  getById(id: number): Observable<EmailNotificationDetail> {
    return this.http.get<EmailNotificationDetail>(`${this.baseUrl}/${id}`);
  }

  /** Chỉ dùng được với email chưa gửi thành công; Backend chặn phần còn lại. */
  requeue(id: number): Observable<EmailNotificationDetail> {
    return this.http.post<EmailNotificationDetail>(`${this.baseUrl}/${id}/requeue`, {});
  }
}
