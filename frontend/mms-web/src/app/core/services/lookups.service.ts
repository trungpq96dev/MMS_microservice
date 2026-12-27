import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { BehaviorSubject, Observable, shareReplay, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { LookupItem } from '../models/master-data.models';

/**
 * Danh mục đổ dropdown. Dùng shareReplay để nhiều màn hình mở cùng lúc không
 * gọi lại API; có hàm refresh*() khi Admin thêm/sửa Master Data.
 */
@Injectable({ providedIn: 'root' })
export class LookupsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/lookups`;

  private readonly categoriesTrigger = new BehaviorSubject<void>(undefined);
  private readonly unitsTrigger = new BehaviorSubject<void>(undefined);
  private readonly suppliersTrigger = new BehaviorSubject<void>(undefined);
  private readonly rolesTrigger = new BehaviorSubject<void>(undefined);
  private readonly configTrigger = new BehaviorSubject<void>(undefined);

  readonly categories$ = this.cached<LookupItem[]>('material-categories', this.categoriesTrigger);
  readonly unitsOfMeasure$ = this.cached<LookupItem[]>('units-of-measure', this.unitsTrigger);
  readonly suppliers$ = this.cached<LookupItem[]>('suppliers', this.suppliersTrigger);
  readonly roles$ = this.cached<LookupItem[]>('roles', this.rolesTrigger);
  readonly systemConfig$ = this.cached<Record<string, string>>('system-config', this.configTrigger);

  refreshCategories(): void {
    this.categoriesTrigger.next();
  }

  refreshUnits(): void {
    this.unitsTrigger.next();
  }

  refreshSuppliers(): void {
    this.suppliersTrigger.next();
  }

  refreshRoles(): void {
    this.rolesTrigger.next();
  }

  private cached<T>(path: string, trigger$: BehaviorSubject<void>): Observable<T> {
    return trigger$.pipe(
      switchMap(() => this.http.get<T>(`${this.baseUrl}/${path}`)),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
  }
}
