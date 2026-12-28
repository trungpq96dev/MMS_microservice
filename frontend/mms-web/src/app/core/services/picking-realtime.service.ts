import { Injectable, NgZone, inject, signal } from '@angular/core';
import {
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  HttpTransportType,
  LogLevel,
} from '@microsoft/signalr';
import { environment } from '../../../environments/environment';
import { AuthService } from '../auth/auth.service';

/**
 * Kênh đẩy của màn lấy hàng: nối SignalR tới /hubs/picking, vào nhóm theo phiếu
 * đang mở, và gọi lại người đăng ký khi máy chủ báo bảng đã đổi.
 *
 * Kênh chỉ mang tín hiệu "phiếu X đã đổi", không mang dữ liệu: màn hình nhận
 * tín hiệu rồi gọi GET /api/picking/{id} như mọi khi, nên quyền xem và cache
 * vẫn một đường. Mất kênh thì màn hình tự chuyển sang hỏi lại định kỳ; kênh
 * không phải điều kiện để làm việc, chỉ làm màn hình đúng sớm hơn.
 */
@Injectable({ providedIn: 'root' })
export class PickingRealtimeService {
  private readonly auth = inject(AuthService);
  private readonly zone = inject(NgZone);

  private connection: HubConnection | null = null;
  private starting: Promise<void> | null = null;
  private readonly watchers = new Map<number, Set<() => void>>();

  /** true khi kênh đang nối; màn hình dùng để quyết định có cần hỏi lại định kỳ không. */
  readonly connected = signal(false);

  /**
   * Theo dõi một phiếu. Trả về hàm hủy theo dõi; hết người theo dõi thì đóng
   * kết nối, vì phần lớn thời gian không ai mở màn lấy hàng.
   */
  watch(issueRequestId: number, onChanged: () => void): () => void {
    let handlers = this.watchers.get(issueRequestId);

    if (!handlers) {
      handlers = new Set();
      this.watchers.set(issueRequestId, handlers);
    }

    handlers.add(onChanged);
    void this.ensureStarted().then(() => this.join(issueRequestId));

    return () => {
      handlers.delete(onChanged);

      if (handlers.size === 0) {
        this.watchers.delete(issueRequestId);
        void this.leave(issueRequestId);
      }

      if (this.watchers.size === 0) {
        void this.stop();
      }
    };
  }

  /** Thử nối lại khi kênh đứt mà vẫn có người theo dõi (gọi từ nhịp hỏi lại định kỳ). */
  retry(): void {
    if (this.watchers.size > 0 && !this.connected()) {
      void this.ensureStarted().then(() => {
        for (const id of this.watchers.keys()) {
          void this.join(id);
        }
      });
    }
  }

  private hubUrl(): string {
    return `${environment.apiBaseUrl.replace(/\/api\/?$/, '')}/hubs/picking`;
  }

  private ensureStarted(): Promise<void> {
    if (this.starting) {
      return this.starting;
    }

    this.starting = this.startCore().finally(() => (this.starting = null));
    return this.starting;
  }

  private async startCore(): Promise<void> {
    if (!this.connection) {
      const connection = new HubConnectionBuilder()
        // Vào thẳng WebSocket: bước negotiate là request riêng, chạy nhiều bản Warehouse thì nó có thể rơi vào bản khác.
        .withUrl(this.hubUrl(), {
          accessTokenFactory: () => this.auth.accessToken ?? '',
          skipNegotiation: true,
          transport: HttpTransportType.WebSockets,
        })
        .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
        .configureLogging(LogLevel.Warning)
        .build();

      connection.on('boardChanged', (event: { issueRequestId: number }) =>
        this.zone.run(() => this.watchers.get(event.issueRequestId)?.forEach((handler) => handler())),
      );
      connection.onreconnecting(() => this.zone.run(() => this.connected.set(false)));
      connection.onreconnected(() =>
        this.zone.run(() => {
          this.connected.set(true);
          // Lúc đứt kênh có thể đã lỡ sự kiện: vào lại nhóm và đọc lại một lần.
          for (const [id, handlers] of this.watchers) {
            void this.join(id);
            handlers.forEach((handler) => handler());
          }
        }),
      );
      connection.onclose(() => this.zone.run(() => this.connected.set(false)));

      this.connection = connection;
    }

    if (this.connection.state !== HubConnectionState.Disconnected) {
      return;
    }

    try {
      await this.connection.start();
      this.zone.run(() => this.connected.set(true));
    } catch {
      // Không nối được (API tắt, proxy không chuyển WebSocket): để màn hình hỏi
      // lại định kỳ; retry() sẽ thử lại ở nhịp sau.
      this.zone.run(() => this.connected.set(false));
    }
  }

  private async join(issueRequestId: number): Promise<void> {
    if (this.connection?.state === HubConnectionState.Connected) {
      try {
        await this.connection.invoke('Watch', issueRequestId);
      } catch {
        // Kênh vừa đứt giữa chừng; onreconnected sẽ vào lại nhóm.
      }
    }
  }

  private async leave(issueRequestId: number): Promise<void> {
    if (this.connection?.state === HubConnectionState.Connected) {
      try {
        await this.connection.invoke('Unwatch', issueRequestId);
      } catch {
        // Bỏ qua: rời nhóm thất bại chỉ tốn vài tin nhắn thừa.
      }
    }
  }

  private async stop(): Promise<void> {
    const connection = this.connection;
    this.connection = null;
    this.connected.set(false);

    if (connection) {
      try {
        await connection.stop();
      } catch {
        // Đã đóng rồi.
      }
    }
  }
}
