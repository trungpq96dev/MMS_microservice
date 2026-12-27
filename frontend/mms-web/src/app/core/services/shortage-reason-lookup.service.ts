import { Injectable, inject } from '@angular/core';
import { Observable, shareReplay } from 'rxjs';
import { ShortageReason, ShortageReasonScope } from '../models/master-data.models';
import { MasterCatalogService } from './master-catalog.service';

/**
 * Danh sách lý do thiếu hàng đổ vào combobox trên màn Picking và Receiving.
 * Mỗi phạm vi gọi API một lần rồi dùng lại, vì một phiếu có hàng chục dòng và
 * mỗi dòng một ô chọn.
 */
@Injectable({ providedIn: 'root' })
export class ShortageReasonLookupService {
  private readonly catalog = inject(MasterCatalogService);
  private readonly cache = new Map<ShortageReasonScope, Observable<ShortageReason[]>>();

  forScope(scope: ShortageReasonScope): Observable<ShortageReason[]> {
    const hit = this.cache.get(scope);
    if (hit) return hit;

    const stream = this.catalog
      .listActiveShortageReasons(scope)
      .pipe(shareReplay({ bufferSize: 1, refCount: false }));

    this.cache.set(scope, stream);
    return stream;
  }

  /** Gọi sau khi Admin sửa master để màn đang mở lấy lại danh sách mới. */
  clear(): void {
    this.cache.clear();
  }
}
