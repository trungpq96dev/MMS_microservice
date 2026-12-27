import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Dashboard } from '../models/dashboard.models';

@Injectable({ providedIn: 'root' })
export class DashboardService {
  private readonly http = inject(HttpClient);

  /** Cả màn hình tổng quan trong một lần gọi duy nhất. */
  get(days = 7): Observable<Dashboard> {
    const params = new HttpParams().set('days', days);
    return this.http.get<Dashboard>(`${environment.apiBaseUrl}/dashboard`, { params });
  }
}
