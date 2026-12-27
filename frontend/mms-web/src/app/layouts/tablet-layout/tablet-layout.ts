import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

/**
 * Vỏ cho màn tablet: không menu, không thanh tiêu đề, chiếm trọn màn hình.
 *
 * Tablet đặt ở kệ hàng chỉ làm đúng một việc, nên mọi pixel thuộc về bảng lấy
 * hàng. Mọi thứ cần bấm — đổi phiếu, lật trang, bắt đầu, kết thúc — nằm trong
 * chính màn đó, cỡ ngón tay, không phải trong một menu bên cạnh.
 */
@Component({
  selector: 'app-tablet-layout',
  imports: [RouterOutlet],
  template: '<div class="tablet-shell"><router-outlet /></div>',
  styles: [
    `
      .tablet-shell {
        position: fixed;
        inset: 0;
        overflow: hidden;
        background: #eef2f7;
        color: #0f172a;
        font-family: Inter, Roboto, system-ui, sans-serif;
      }
    `,
  ],
})
export class TabletLayout {}
