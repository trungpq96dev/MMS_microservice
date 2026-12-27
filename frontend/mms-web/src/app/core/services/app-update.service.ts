import { ApplicationRef, Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { concat, filter, first, interval } from 'rxjs';

import { environment } from '../../../environments/environment';

/**
 * Báo có bản mới, và chỉ tải lại khi người dùng đồng ý.
 *
 * Service worker tải bản mới về nền rồi nằm chờ. Tự `location.reload()` ngay
 * lúc ấy là cách nhanh nhất để mất việc của người đang đứng ở kệ: họ quét được
 * 7/12 dòng, màn hình chớp một cái, phiếu về lại bước quét mã. Thao tác đã gửi
 * thì server giữ, nhưng dòng đang mở và chỗ đang đứng thì mất.
 *
 * Nên mặc định ở đây chỉ hiện một thanh chờ sẵn, không tự tắt, để người ta
 * bấm "Tải lại" vào lúc vừa xong một phiếu.
 *
 * Ngoại lệ là bản demo: `environment.autoUpdate` bật thì nạp lại ngay không
 * hỏi. Lúc demo không có ai đang quét dở để mà làm mất việc, trong khi cái giá
 * của việc chờ thì đắt — sửa xong một lỗi là phải cầm từng máy đi xóa dữ liệu
 * trang mới thấy thay đổi, vì service worker giữ bản cũ đến lúc được kích hoạt.
 *
 * Máy quét trong kho thường mở app từ sáng đến tối không đóng, nên ngoài lần
 * kiểm tra lúc khởi động còn hẹn giờ hỏi lại theo
 * `environment.updateCheckIntervalMs` — không có nó thì bản vá nằm trên server
 * cả ngày mà máy không biết.
 */
@Injectable({ providedIn: 'root' })
export class AppUpdateService {
  private readonly updates = inject(SwUpdate);
  private readonly appRef = inject(ApplicationRef);
  private readonly snackBar = inject(MatSnackBar);

  private started = false;

  start(): void {
    // Chạy `ng serve` hoặc trình duyệt không cho dùng service worker thì
    // `isEnabled` false; lúc đó mọi thứ dưới đây là vô nghĩa.
    if (this.started || !this.updates.isEnabled) {
      return;
    }

    this.started = true;

    this.updates.versionUpdates
      .pipe(filter((event): event is VersionReadyEvent => event.type === 'VERSION_READY'))
      .subscribe(() => (environment.autoUpdate ? this.reloadNow() : this.promptReload()));

    // Hỏng cache đến mức service worker không vá được: phải nạp lại từ mạng,
    // không còn đường nào khác.
    this.updates.unrecoverable.subscribe(() => {
      this.snackBar
        .open('Offline data is corrupted; please reload the application.', 'Reload')
        .onAction()
        .subscribe(() => document.location.reload());
    });

    this.schedulePolling();
  }

  /**
   * Chỉ dùng khi environment.autoUpdate bật.
   *
   * Vẫn phải activateUpdate() trước khi nạp lại: không gọi thì service worker
   * tiếp tục trả bản cũ và trang nạp lại bao nhiêu lần cũng vẫn là bản cũ -
   * đúng cái bẫy khiến người ta tưởng bản vá chưa deploy.
   */
  private reloadNow(): void {
    this.snackBar.open('Đang cập nhật bản mới...', undefined, { duration: 2000 });

    void this.updates
      .activateUpdate()
      .then(() => document.location.reload())
      // Kích hoạt hỏng thì đừng im lặng: để người dùng tự bấm còn hơn kẹt ở
      // bản cũ mà không biết vì sao.
      .catch(() => this.promptReload());
  }

  private promptReload(): void {
    this.snackBar
      .open('A new version is available. Reload when you finish your current task.', 'Reload')
      .onAction()
      .subscribe(() => {
        void this.updates.activateUpdate().then(() => document.location.reload());
      });
  }

  /**
   * Chờ app ổn định rồi mới hẹn giờ: một `interval` bật lúc khởi động giữ
   * Angular ở trạng thái "chưa ổn định" mãi mãi, và khi đó service worker của
   * Angular không bao giờ đăng ký (nó đợi app stable).
   */
  private schedulePolling(): void {
    const stable = this.appRef.isStable.pipe(first((isStable) => isStable));

    concat(stable, interval(environment.updateCheckIntervalMs)).subscribe(() => {
      this.updates.checkForUpdate().catch(() => {
        /* mất mạng: lần hẹn giờ sau hỏi lại */
      });
    });
  }
}
