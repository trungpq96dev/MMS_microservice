import { Component, DestroyRef, computed, effect, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Observable, interval } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { PickingBoard, PickingLine } from '../../../core/models/picking.models';
import { toApiError } from '../../../core/services/api-error';
import { ConnectivityService } from '../../../core/services/connectivity.service';
import { NotificationService } from '../../../core/services/notification.service';
import { PickingRealtimeService } from '../../../core/services/picking-realtime.service';
import { PickingService } from '../../../core/services/picking.service';
import { ShortageReasonSelectComponent } from '../../../shared/components/shortage-reason-select';
import {
  PickingLineStatusLabel,
  pickingActualLimit,
  pickingLineStatus,
} from '../shared/picking-rules';
import {
  ReasonDialog,
  ReasonDialogData,
} from '../../../shared/components/reason-dialog/reason-dialog';

/**
 * Bảng lấy hàng của một phiếu: nhận phiếu, gõ số thực lấy, chọn lý do thiếu,
 * chốt phiếu. Chỉ có một cách ghi số — gõ vào cột Actual.
 *
 * Nằm riêng ra vì được dùng ở hai chỗ: mở ngay dưới dòng trong danh sách
 * Picking (PC), và trong màn chi tiết /picking/desktop/:id cho ai mở bằng link.
 * Hai chỗ đó phải cư xử giống hệt nhau, nên chúng dùng chung đúng một đoạn mã
 * chứ không phải hai bản chép tay.
 *
 * Mọi thao tác trả về nguyên bảng từ Backend, nên component không bao giờ tự
 * đoán trạng thái mới; bảng mới đó cũng được đẩy ngược lên cho nơi chứa nó
 * (qua boardChange) để danh sách cập nhật tiến độ mà không phải gọi lại API.
 */
@Component({
  selector: 'app-picking-inline-board',
  imports: [
    DatePipe,
    FormsModule,
    ShortageReasonSelectComponent,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
    MatTooltipModule,
    MatDialogModule,
  ],
  templateUrl: './picking-inline-board.html',
  styleUrl: './picking.scss',
})
export class PickingInlineBoard {
  private readonly picking = inject(PickingService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly auth = inject(AuthService);
  private readonly connectivity = inject(ConnectivityService);
  private readonly realtime = inject(PickingRealtimeService);
  private readonly destroyRef = inject(DestroyRef);

  /** Hỏi lại định kỳ khi không có kênh đẩy; đủ thưa để không làm phiền API. */
  private static readonly PollEveryMs = 10_000;

  readonly requestId = input.required<number>();

  /**
   * Mở ngay trong danh sách: bỏ phần nhắc việc và dòng trạng thái phiên, vì
   * cột Picker của danh sách đã nói ai đang giữ phiếu.
   */
  readonly compact = input(false);

  /** Bảng mới sau mỗi thao tác, cho nơi chứa dùng lại. */
  readonly boardChange = output<PickingBoard>();

  protected readonly isOnline = this.connectivity.isOnline;
  protected readonly busy = signal(false);
  protected readonly board = signal<PickingBoard | null>(null);

  /** Ghi được lên phiếu khi phiên còn hiệu lực, thuộc về mình và chưa xuất kho. */
  protected readonly canEdit = computed(() => {
    const board = this.board();

    return !!board?.session?.isActive && !!board.session.isMine && !board.transaction;
  });

  protected readonly canForceRelease = computed(() => {
    const board = this.board();

    return (
      !!board?.session?.isActive &&
      !board.session.isMine &&
      // E36: backend đòi quyền Picking.ForceRelease, nên nút cũng hỏi đúng nó.
      this.auth.hasPermission('Picking.ForceRelease')
    );
  });

  constructor() {
    // Mỗi lần đổi phiếu thì đọc lại và nghe tín hiệu của đúng phiếu đó: trong
    // danh sách, cùng một component có thể được dùng lại cho dòng khác.
    effect((onCleanup) => {
      const id = this.requestId();

      this.board.set(null);
      this.load(id);

      // Tablet ở kệ hàng, máy quét cầm tay, GPS thu hồi phiên: ai đổi bảng này
      // thì máy chủ báo, màn hình đọc lại.
      const unwatch = this.realtime.watch(id, () => this.refreshSilently());
      onCleanup(unwatch);
    });

    interval(PickingInlineBoard.PollEveryMs)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        if (!this.realtime.connected() && this.isOnline()) {
          this.realtime.retry();
          this.refreshSilently();
        }
      });
  }

  protected load(id = this.requestId()): void {
    this.run(this.picking.getBoard(id));
  }

  protected claim(): void {
    const board = this.board();

    if (!board) {
      return;
    }

    this.run(this.picking.claim(board.requestNumber), `Claimed request ${board.requestNumber}.`);
  }

  /** Đọc lại bảng mà không bật thanh bận, không báo lỗi: đây là làm mới nền. */
  private refreshSilently(): void {
    if (this.busy() || this.board()?.transaction) {
      return;
    }

    this.picking.getBoard(this.requestId()).subscribe({
      next: (board) => this.publish(board),
      error: () => undefined,
    });
  }

  /**
   * Hủy một lần quét của máy quét hoặc tablet. Người ngồi bàn là người sửa sai
   * cho hai màn kia, nên nút này phải ở đây chứ không chỉ ở chỗ quét.
   */
  protected voidScan(scanId: number): void {
    this.ask({
      title: 'Void This Scan',
      message:
        'The quantity will be deducted from picking progress. The scan remains recorded in history.',
      reasonLabel: 'Void reason',
      confirmLabel: 'Void Scan',
      reasonRequired: true,
      danger: true,
    }).subscribe((reason) => {
      if (reason) {
        this.run(this.picking.voidScan(this.requestId(), scanId, reason), 'Scan voided.');
      }
    });
  }

  protected actualLimit(line: PickingLine): number {
    return pickingActualLimit(line);
  }

  protected statusLabel(line: PickingLine): string {
    return PickingLineStatusLabel[pickingLineStatus(line)];
  }

  protected statusKind(line: PickingLine): string {
    return pickingLineStatus(line);
  }

  /**
   * Ô Actual: người ở kho đếm rồi gõ số, Backend tự quy ra kiện nguyên theo
   * FIFO cộng phần lẻ.
   */
  protected setActual(line: PickingLine, input: HTMLInputElement): void {
    // Enter làm ô mất focus rồi mới lưu, nên chỉ có đúng một lần gửi cho mỗi
    // lần sửa: hai lần gửi sát nhau từng cộng dồn thành con số gấp đôi.
    if (this.busy()) {
      return;
    }

    const raw = input.value.trim();
    const value = Number(raw);
    const limit = this.actualLimit(line);

    if (raw === '' || Number.isNaN(value) || value < 0 || value > limit) {
      this.notifications.error(
        `${line.materialCode}: actual must stay between 0 and ${limit} ${line.uomCode}.`,
      );
      // Trả ô về đúng con số Backend đang giữ, không để nó hiển thị một con số
      // chưa bao giờ được ghi.
      input.value = String(line.scannedQuantity);
      return;
    }

    if (value === line.scannedQuantity) {
      return;
    }

    this.run(
      this.picking.setLineActualQuantity(this.requestId(), line.issueRequestDetailId, value),
      `${line.materialCode}: actual ${value} ${line.uomCode}.`,
    );
  }

  /** Lý do thiếu lưu ngay chứ không đợi lúc chốt, nên màn khác thấy qua SignalR. */
  protected setReason(line: PickingLine, reasonId: number | null): void {
    if (reasonId === line.shortageReasonId) {
      return;
    }

    this.run(
      this.picking.setLineShortageReason(this.requestId(), line.issueRequestDetailId, reasonId),
      reasonId === null
        ? `Cleared the shortage reason on ${line.materialCode}.`
        : `Shortage reason saved for ${line.materialCode}.`,
    );
  }

  /**
   * Chốt phiếu — một nút, như màn tablet.
   *
   * Lấy thiếu không phải là một việc khác: lấy đủ thì chốt thẳng, lấy thiếu mà
   * mọi dòng thiếu đã có lý do thì vẫn chốt được, chỉ thêm một bước xác nhận vì
   * phần thiếu được hoàn về ngân sách phòng ban. Hai nút cạnh nhau bắt người
   * dùng tự phân loại việc mình đang làm, trong khi chính cái bảng trước mặt đã
   * nói rõ phiếu đủ hay thiếu.
   */
  protected readonly canFinish = computed(() => {
    const board = this.board();

    return !!board && (board.canComplete || board.canCloseShort);
  });

  protected readonly finishLabel = computed(() =>
    this.board()?.canComplete ? 'Complete Issue' : 'Finish Short',
  );

  /** Vì sao chưa chốt được: nói ra ngay trên nút, đừng để người dùng đoán. */
  protected readonly finishHint = computed(() => {
    const board = this.board();

    if (!board) {
      return '';
    }

    if (board.canComplete) {
      return 'All lines picked in full — complete and issue stock';
    }

    if (board.canCloseShort) {
      const refund = board.refundAmount.toLocaleString('vi-VN');

      return `All short lines have a reason — finish short and refund ${refund} ₫ to department budget`;
    }

    if (!board.hasAnythingPicked) {
      return 'Nothing picked yet: enter actual quantity for at least one line';
    }

    const missing = board.shortLineCount - board.settledShortLineCount;

    return `${missing} short line(s) still missing a reason`;
  });

  protected finish(): void {
    const board = this.board();

    if (!board) {
      return;
    }

    if (board.canComplete) {
      this.run(this.picking.complete(this.requestId(), false, null), 'Goods issued successfully.');
      return;
    }

    const refund = board.refundAmount.toLocaleString('vi-VN');

    this.ask({
      title: 'Finish picking short',
      message:
        `${board.shortLineCount} short line(s) already have a reason. Finishing now issues picked quantities ` +
        `and refunds ${refund} ₫ to the department budget. Add a note only if needed ` +
        `on the issue slip.`,
      reasonLabel: 'Additional note (optional)',
      confirmLabel: 'Finish Short',
      reasonRequired: false,
      danger: true,
    }).subscribe((reason) => {
      // undefined = người dùng đóng hộp thoại; null = xác nhận mà không ghi chú.
      if (reason === undefined) {
        return;
      }

      this.run(
        this.picking.complete(this.requestId(), true, reason?.trim() || null),
        'Request closed short.',
      );
    });
  }

  protected release(): void {
    this.ask({
      title: 'Release Picking Session',
      message: 'Picked quantities will be preserved so another user can claim and continue picking.',
      reasonLabel: 'Reason',
      confirmLabel: 'Release Session',
      reasonRequired: false,
    }).subscribe((reason) => {
      if (reason !== undefined) {
        this.run(this.picking.release(this.requestId(), reason), 'Picking session released.');
      }
    });
  }

  protected forceRelease(): void {
    this.ask({
      title: 'Force Release Session',
      message: 'Take over this request from the current picker. The reason will be recorded in the audit log.',
      reasonLabel: 'Release reason',
      confirmLabel: 'Force Release',
      reasonRequired: true,
      danger: true,
    }).subscribe((reason) => {
      if (reason) {
        this.run(this.picking.forceRelease(this.requestId(), reason), 'Session force-released.');
      }
    });
  }

  /** undefined = đóng hộp thoại; null = xác nhận mà không nhập lý do. */
  private ask(data: ReasonDialogData): Observable<string | null | undefined> {
    return this.dialog.open(ReasonDialog, { data }).afterClosed();
  }

  private publish(board: PickingBoard): void {
    this.board.set(board);
    this.boardChange.emit(board);
  }

  /**
   * Màn PC luôn làm việc trực tiếp với Backend: không có hàng đợi ngoại tuyến ở
   * đây. Gõ một con số rồi tưởng đã ghi, trong khi nó còn nằm trong máy, là thứ
   * duy nhất tệ hơn việc phải chờ mạng về (OQ-07). Quét ngoại tuyến vẫn là việc
   * của màn barcode.
   */
  private run(call: Observable<PickingBoard>, success?: string): void {
    this.busy.set(true);

    call.subscribe({
      next: (board) => {
        this.busy.set(false);
        this.publish(board);

        if (success) {
          this.notifications.success(success);
        }
      },
      error: (error) => {
        this.busy.set(false);
        this.notifications.error(toApiError(error).message);

        // Đọc lại sau khi lỗi: phần lớn lỗi ở đây là do trạng thái đã đổi
        // (người khác nhận mất, dòng đã được ghi từ máy quét), nên màn hình cũ
        // đang nói sai.
        this.picking.getBoard(this.requestId()).subscribe({
          next: (board) => this.publish(board),
          error: () => undefined,
        });
      },
    });
  }
}
