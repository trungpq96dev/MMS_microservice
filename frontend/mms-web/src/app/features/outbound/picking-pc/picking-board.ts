import { Component, computed, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router } from '@angular/router';
import { PickingBoard } from '../../../core/models/picking.models';
import { ConnectivityService } from '../../../core/services/connectivity.service';
import { PickingRealtimeService } from '../../../core/services/picking-realtime.service';
import { PickingInlineBoard } from './picking-inline-board';

/**
 * Một phiếu lấy hàng mở trên trang riêng (/picking/desktop/:id).
 *
 * Việc nhập liệu nằm trong <app-picking-inline-board>, đúng cái bảng mà danh
 * sách Picking (PC) mở ngay dưới dòng. Trang này chỉ thêm phần bao quanh mà
 * danh sách không cần: tiêu đề phiếu, tiến độ tổng, phiên lấy hàng và lịch sử
 * quét. Nó còn sống để link cũ, bookmark và ô Dashboard không gãy — người ngồi
 * bàn thì làm thẳng trong danh sách, không phải vào ra từng phiếu.
 */
@Component({
  selector: 'app-picking-board',
  imports: [
    DatePipe,
    MatCardModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
    MatTooltipModule,
    PickingInlineBoard,
  ],
  templateUrl: './picking-board.html',
  styleUrl: './picking.scss',
})
export class PickingBoardPage {
  private readonly router = inject(Router);
  private readonly connectivity = inject(ConnectivityService);
  private readonly realtime = inject(PickingRealtimeService);

  /** Lấy từ route param, dạng chuỗi. */
  readonly id = input.required<string>();

  protected readonly live = this.realtime.connected;
  protected readonly isOnline = this.connectivity.isOnline;

  /** Bảng do component con đọc về; trang này chỉ vẽ lại phần bao quanh. */
  protected readonly board = signal<PickingBoard | null>(null);

  protected readonly requestId = computed(() => Number(this.id()));

  protected back(): void {
    void this.router.navigate(['/picking/desktop']);
  }
}
