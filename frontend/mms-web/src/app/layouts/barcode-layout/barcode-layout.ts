import { Component, computed, inject } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map, startWith } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';

/**
 * Vỏ tối giản cho máy quét cầm tay: một thanh xanh và nội dung, không menu,
 * không sidebar.
 *
 * Máy quét màn 4-5 inch, người dùng đeo găng, bấm trúng một mục menu là may
 * rủi. Ở đây chỉ có ba thứ: quay lại, tên màn, và một bánh răng gom những việc
 * hiếm dùng (đổi sang màn kia, đăng xuất). Cùng ứng dụng, cùng API, cùng quyền
 * với màn trong menu quản trị; chỉ khác cái vỏ.
 */
@Component({
  selector: 'app-barcode-layout',
  imports: [RouterOutlet, MatIconModule, MatMenuModule],
  templateUrl: './barcode-layout.html',
  styleUrl: './barcode-layout.scss',
})
export class BarcodeLayout {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly user = this.auth.user;

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
      startWith(this.router.url),
    ),
    { initialValue: this.router.url },
  );

  protected readonly isReceiving = computed(() => this.url().startsWith('/barcode-receiving'));

  protected readonly title = computed(() =>
    this.isReceiving() ? 'Barcode Receiving' : 'Barcode Picking',
  );

  /** Gốc của màn đang mở, để nút quay lại không nhảy sang màn kia. */
  private readonly home = computed(() =>
    this.isReceiving() ? '/barcode-receiving' : '/barcode-picking',
  );

  protected back(): void {
    // Đang ở màn chi tiết thì về màn quét; đang ở màn quét rồi thì không đi đâu.
    if (this.url() !== this.home()) {
      void this.router.navigate([this.home()]);
    }
  }

  protected goPicking(): void {
    void this.router.navigate(['/barcode-picking']);
  }

  protected goReceiving(): void {
    void this.router.navigate(['/barcode-receiving']);
  }

  protected logout(): void {
    // Đăng nhập lại thì quay về đúng màn quét, không phải Dashboard.
    this.auth.logout(this.home());
  }
}
