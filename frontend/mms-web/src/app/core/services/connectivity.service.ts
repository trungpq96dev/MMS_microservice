import { DestroyRef, Injectable, inject, signal } from '@angular/core';

/**
 * Chỉ báo trạng thái kết nối mạng của trình duyệt / thiết bị kho.
 *
 * Hệ thống vận hành realtime (không xếp hàng đợi quét offline), nên tín hiệu
 * `navigator.onLine` giúp nhân viên kho nhận biết ngay khi mất WiFi để kiểm
 * tra lại đường truyền trước khi quét tiếp.
 */
@Injectable({ providedIn: 'root' })
export class ConnectivityService {
  private readonly destroyRef = inject(DestroyRef);
  private readonly state = signal(navigator.onLine);

  readonly isOnline = this.state.asReadonly();

  constructor() {
    const online = () => this.state.set(true);
    const offline = () => this.state.set(false);

    window.addEventListener('online', online);
    window.addEventListener('offline', offline);

    this.destroyRef.onDestroy(() => {
      window.removeEventListener('online', online);
      window.removeEventListener('offline', offline);
    });
  }
}
