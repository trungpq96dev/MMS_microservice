import { DecimalPipe } from '@angular/common';
import {
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { PickingBoard, PickingLine, PickingQueueItem } from '../../../core/models/picking.models';
import { toApiError } from '../../../core/services/api-error';
import { PickingRealtimeService } from '../../../core/services/picking-realtime.service';
import { PickingService } from '../../../core/services/picking.service';
import { ShortageReasonSelectComponent } from '../../../shared/components/shortage-reason-select';
import {
  ReasonDialog,
  ReasonDialogData,
} from '../../../shared/components/reason-dialog/reason-dialog';
import {
  PickingLineStatus,
  PickingLineStatusLabel,
  pickingActualLimit,
  pickingLineStatus,
} from '../shared/picking-rules';
import { TabletKeypad } from '../../../shared/tablet/tablet-keypad';

/** Một dòng đã tính sẵn mọi thứ cần vẽ, để template không phải nghĩ. */
interface TabletRow {
  line: PickingLine;
  status: string;
  statusKind: PickingLineStatus;
  limit: number;
  limitLabel: string;
  lowStock: boolean;
  canEdit: boolean;
  canReason: boolean;
}

/**
 * Màn lấy hàng trên tablet (spec 7.2 bước 6-14).
 *
 * Khác hẳn màn Picking (PC) và máy quét cầm tay: ở đây người ở kho **gõ** số
 * thực lấy chứ không quét QR — tablet không có đầu đọc, và dán mã lên từng kiện
 * nhỏ là việc của máy barcode. Backend nhận con số rồi tự quy ra kiện nguyên
 * theo FIFO cộng phần lẻ, nên sổ kiện vẫn khớp tồn của lô.
 *
 * Bảng cố định 10 dòng một trang, chia đều chiều cao màn hình, không thanh cuộn: lật trang bằng Back/Next.
 * Mọi thao tác trả về nguyên bảng, nên màn hình không bao giờ tự đoán trạng
 * thái mới — và màn PC đang mở cùng phiếu thấy ngay qua SignalR.
 */
@Component({
  selector: 'app-picking-tablet-board',
  imports: [DecimalPipe, ShortageReasonSelectComponent, TabletKeypad],
  templateUrl: './picking-tablet-board.html',
  styleUrl: '../../../shared/tablet/tablet-board.scss',
})
export class PickingTabletBoardPage {
  private static readonly RowsPerPage = 10;

  private readonly picking = inject(PickingService);
  private readonly realtime = inject(PickingRealtimeService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  /** Trống khi vào thẳng /picking/tablet: chưa chọn phiếu nào. */
  readonly id = input<string>('');

  protected readonly board = signal<PickingBoard | null>(null);
  protected readonly others = signal<PickingQueueItem[]>([]);
  protected readonly page = signal(0);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly lastAction = signal('');
  protected readonly padFor = signal<PickingLine | null>(null);

  protected readonly requestId = computed(() => Number(this.id()) || 0);

  protected readonly chosen = computed(() => this.requestId() > 0);

  protected readonly started = computed(() => {
    const session = this.board()?.session;

    return !!session?.isActive && !!session.isMine;
  });

  protected readonly posted = computed(() => !!this.board()?.transaction);

  protected readonly rows = computed<TabletRow[]>(() => {
    const board = this.board();

    if (!board) {
      return [];
    }

    const from = this.page() * PickingTabletBoardPage.RowsPerPage;

    return board.lines
      .slice(from, from + PickingTabletBoardPage.RowsPerPage)
      .map((line) => this.toRow(line));
  });

  protected readonly pageCount = computed(() =>
    Math.max(1, Math.ceil((this.board()?.lines.length ?? 0) / PickingTabletBoardPage.RowsPerPage)),
  );

  /** Ô trống kẻ sẵn cho trang cuối: bảng luôn đủ 10 dòng, không hụt lưới. */
  protected readonly blanks = computed(() =>
    Array.from({ length: PickingTabletBoardPage.RowsPerPage - this.rows().length }),
  );

  protected readonly atFirst = computed(() => this.page() === 0);
  protected readonly atLast = computed(() => this.page() >= this.pageCount() - 1);

  /** Chấm tròn chỉ trang: nhìn là biết đang ở trang nào, còn mấy trang. Phiếu
      dài quá mười trang thì thôi — một dãy chấm dài không nói thêm được gì. */
  protected readonly pageDots = computed(() => {
    const count = this.pageCount();

    return count > 1 && count <= 10 ? Array.from({ length: count }) : [];
  });

  protected readonly shortCount = computed(() => this.board()?.shortLineCount ?? 0);
  protected readonly settledCount = computed(() => this.board()?.settledShortLineCount ?? 0);

  protected readonly doneCount = computed(
    () => this.board()?.lines.filter((line) => line.isComplete).length ?? 0,
  );

  protected readonly allPartsDone = computed(() => {
    const board = this.board();
    return (
      !!board &&
      board.lines.length > 0 &&
      board.lines.every((line) => line.isComplete || !!line.shortageReasonId)
    );
  });

  protected readonly orderStatusKind = computed<'pending' | 'doing' | 'done'>(() => {
    const board = this.board();
    if (!board) return 'pending';
    if (board.transaction || this.allPartsDone()) return 'done';
    if (this.started() || board.session?.isActive || board.lines.some((l) => l.scannedQuantity > 0)) {
      return 'doing';
    }
    return 'pending';
  });

  protected readonly orderStatus = computed(() => {
    const board = this.board();
    if (!board) return '—';
    if (board.transaction) return 'Issued';
    if (this.allPartsDone()) return 'Done';
    if (this.started() || board.session?.isActive || board.lines.some((l) => l.scannedQuantity > 0)) {
      return 'Picking';
    }
    return 'Not started';
  });

  protected readonly canFinish = computed(() => {
    const board = this.board();

    return !!board && this.allPartsDone() && (board.canComplete || board.canCloseShort);
  });

  protected readonly finishLabel = computed(() => 'Finish');

  protected readonly phase = computed(() => {
    const board = this.board();

    if (!board) return this.chosen() ? 'Loading…' : 'No order chosen';
    if (board.transaction) return `Issued ${board.transaction.transactionNumber}`;
    if (this.started()) return 'Picking';
    if (board.session?.isActive) return `Held by ${board.session.claimedByFullName}`;

    return 'Not started';
  });

  /** Trần và lời giải thích cho bàn phím đang mở. */
  protected readonly padLimit = computed(() => {
    const line = this.padFor();

    return line ? Math.min(line.requestedQuantity, line.availableStock) : 0;
  });

  protected readonly padLimitLabel = computed(() => {
    const line = this.padFor();

    return line ? `Plan ${line.requestedQuantity} · stock ${line.availableStock}` : '';
  });

  constructor() {
    let unwatch: (() => void) | null = null;

    // Đổi phiếu ở combobox giữ nguyên component, chỉ đổi tham số route — nên
    // phải nạp lại theo tín hiệu, không chỉ một lần lúc dựng màn.
    effect(() => {
      const requestId = this.requestId();

      untracked(() => {
        this.page.set(0);
        this.board.set(null);
        this.message.set('');
        this.padFor.set(null);
        unwatch?.();
        unwatch = null;

        if (!requestId) {
          return;
        }

        this.reload();
        unwatch = this.realtime.watch(requestId, () => this.refreshSilently());
      });
    });

    this.loadOthers();
    this.destroyRef.onDestroy(() => unwatch?.());
  }

  // ------------------------------------------------------------ dữ liệu --

  protected reload(): void {
    this.run(() => this.picking.getBoard(this.requestId()));
  }

  private refreshSilently(): void {
    if (this.busy()) {
      return;
    }

    this.picking.getBoard(this.requestId()).subscribe({
      next: (board) => this.board.set(board),
      error: () => undefined,
    });
  }

  /**
   * Danh sách phiếu để chọn lấy từ cùng một chỗ với màn PC (/api/picking/queue):
   * hai màn phải cùng hiểu "phiếu còn việc" là gì, nếu không người ở kệ hàng
   * nhìn thấy một danh sách, người ở bàn nhìn thấy một danh sách khác.
   */
  private loadOthers(): void {
    this.picking.queue().subscribe({
      next: (items) => this.others.set(items),
      error: () => undefined,
    });
  }

  protected openRequest(event: Event): void {
    const id = Number((event.target as HTMLSelectElement).value);

    if (id === this.requestId()) {
      return;
    }

    // Về lại mục trống là bỏ chọn: màn hình trắng bảng, chờ chọn phiếu khác.
    void this.router.navigate(id ? ['/picking/tablet', id] : ['/picking/tablet']);
  }

  // ------------------------------------------------------------ thao tác --

  protected start(): void {
    const number = this.board()?.requestNumber;

    if (number) {
      this.run(() => this.picking.claim(number), `Started picking ${number}.`);
    }
  }

  protected stepPage(delta: number): void {
    this.page.set(Math.min(Math.max(this.page() + delta, 0), this.pageCount() - 1));
  }

  protected openPad(row: TabletRow): void {
    if (row.canEdit) {
      this.message.set('');
      this.padFor.set(row.line);
    }
  }

  protected closePad(): void {
    this.padFor.set(null);
  }

  /** Nút − / + bước 1, giữ trong khoảng cho phép của dòng. */
  protected step(row: TabletRow, delta: number): void {
    const next = Math.min(Math.max(row.line.scannedQuantity + delta, 0), row.limit);

    if (next !== row.line.scannedQuantity) {
      this.setActual(row.line, next);
    }
  }

  protected acceptPad(quantity: number): void {
    const line = this.padFor();
    this.padFor.set(null);

    if (line) {
      this.setActual(line, quantity);
    }
  }

  /**
   * Lấy trọn dòng bằng một cú chạm kép lên ô trạng thái: đúng cái người ở kho
   * làm nhiều nhất — lấy đủ theo kế hoạch — mà không phải gõ lại con số đã in
   * sẵn ngay bên cạnh.
   */
  protected fillLine(row: TabletRow): void {
    if (row.canEdit && row.limit > row.line.scannedQuantity) {
      this.setActual(row.line, row.limit);
    }
  }

  private setActual(line: PickingLine, quantity: number): void {
    this.run(
      () => this.picking.setLineActualQuantity(this.requestId(), line.issueRequestDetailId, quantity),
      `${line.materialCode}: actual ${quantity} ${line.uomCode}.`,
    );
  }

  protected setReason(line: PickingLine, reasonId: number | null): void {
    if (line.isComplete || line.scannedQuantity >= line.requestedQuantity) {
      return;
    }
    if (reasonId !== line.shortageReasonId) {
      this.run(() =>
        this.picking.setLineShortageReason(this.requestId(), line.issueRequestDetailId, reasonId),
      );
    }
  }

  protected finish(): void {
    const board = this.board();

    if (!board) {
      return;
    }

    if (!this.canFinish()) {
      this.message.set('All parts must be Done before finishing this order.');
      return;
    }

    const allowShort = !board.canComplete && board.canCloseShort;
    this.run(() => this.picking.complete(this.requestId(), allowShort, null), 'Goods issued.');
  }

  protected signOut(): void {
    this.auth.logout('/picking/tablet');
  }

  // -------------------------------------------------------------- nội bộ --

  private toRow(line: PickingLine): TabletRow {
    // Trần và nhãn trạng thái lấy từ cùng một chỗ với màn PC: hai màn ghi lên
    // cùng một phiếu thì không được nói hai con số khác nhau.
    const limit = pickingActualLimit(line);
    const canEdit = this.started() && !this.posted();
    const rawStatus = pickingLineStatus(line);
    const statusKind: PickingLineStatus = rawStatus === 'pending' && canEdit ? 'doing' : rawStatus;

    return {
      line,
      limit,
      canEdit,
      statusKind,
      status: PickingLineStatusLabel[statusKind],
      limitLabel: `Plan ${line.requestedQuantity} · stock ${line.availableStock}`,
      lowStock: line.availableStock < line.requestedQuantity,
      canReason: canEdit && !line.isComplete && line.scannedQuantity < line.requestedQuantity,
    };
  }

  private ask(data: ReasonDialogData) {
    return this.dialog.open(ReasonDialog, { data }).afterClosed();
  }

  /**
   * Dải thông báo chỉ nói khi có chuyện: thành công thì xoá lời than cũ đi,
   * vì bảng tự nó đã nói con số mới.
   */
  private run(call: () => Observable<PickingBoard>, success?: string): void {
    this.busy.set(true);

    call().subscribe({
      next: (board) => {
        this.busy.set(false);
        this.board.set(board);
        this.message.set('');
        this.lastAction.set(success ?? '');

        // Trang hiện tại có thể vượt quá số trang sau khi dữ liệu đổi.
        if (this.page() > this.pageCount() - 1) {
          this.page.set(this.pageCount() - 1);
        }
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set(toApiError(error).message);

        this.picking.getBoard(this.requestId()).subscribe({
          next: (board) => this.board.set(board),
          error: () => undefined,
        });
      },
    });
  }
}
