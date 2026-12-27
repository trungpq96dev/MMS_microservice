import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import {
  PendingReceivingOrder,
  ReceivingBoard,
  ReceivingLine,
} from '../../../core/models/purchasing.models';
import { toApiError } from '../../../core/services/api-error';
import { ReceivingService } from '../../../core/services/purchasing.service';
import { ShortageReasonSelectComponent } from '../../../shared/components/shortage-reason-select';
import {
  ReasonDialog,
  ReasonDialogData,
} from '../../../shared/components/reason-dialog/reason-dialog';
import { TabletKeypad } from '../../../shared/tablet/tablet-keypad';

interface ReceivingRow {
  line: ReceivingLine;
  actual: number;
  status: string;
  statusKind: 'pending' | 'doing' | 'done' | 'short';
  limit: number;
  limitLabel: string;
  canEdit: boolean;
  canReason: boolean;
}

/**
 * Màn nhận hàng trên tablet (spec 9.1, 9.3).
 *
 * Cùng khung với màn lấy hàng, khác ba chỗ: chọn nhà cung cấp rồi mới tới đơn
 * mua, trần của một dòng là số đã đặt chứ không phải tồn kho, và Finish chốt
 * thành phiếu nhận. Hàng chưa về đủ mà có lý do thì Finish đóng luôn đơn, không
 * phải chờ nhà cung cấp giao nốt.
 */
@Component({
  selector: 'app-receiving-tablet-board',
  imports: [ShortageReasonSelectComponent, TabletKeypad],
  templateUrl: './receiving-tablet-board.html',
  styleUrl: '../../../shared/tablet/tablet-board.scss',
})
export class ReceivingTabletBoardPage {
  private static readonly RowsPerPage = 10;

  private readonly receiving = inject(ReceivingService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);

  /** Trống khi vào thẳng /receiving/tablet: chưa chọn đơn nào. */
  readonly id = input<string>('');

  /** Nhà cung cấp đang lọc, giữ trong địa chỉ để bỏ chọn đơn không mất bộ lọc. */
  readonly supplierParam = input<string>('', { alias: 'supplier' });

  protected readonly board = signal<ReceivingBoard | null>(null);
  protected readonly orders = signal<PendingReceivingOrder[]>([]);
  protected readonly supplier = signal<string>('');
  protected readonly page = signal(0);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly padFor = signal<ReceivingLine | null>(null);

  protected readonly orderId = computed(() => Number(this.id()) || 0);

  protected readonly chosen = computed(() => this.orderId() > 0);

  protected readonly posted = computed(() => this.board()?.status === 'Completed');
  protected readonly open = computed(() => !!this.board()?.canReceive);

  /** Nhà cung cấp rút từ chính danh sách đơn đang chờ nhận. */
  protected readonly suppliers = computed(() => [
    ...new Set(this.orders().map((order) => order.supplierName)),
  ]);

  protected readonly ordersOfSupplier = computed(() => {
    const supplier = this.supplier();

    return this.orders().filter((order) => !supplier || order.supplierName === supplier);
  });

  /** Đơn đang mở có nằm trong danh sách chờ nhận không. */
  protected readonly inList = computed(() =>
    this.ordersOfSupplier().some((order) => order.purchaseOrderId === this.orderId()),
  );

  protected readonly rows = computed<ReceivingRow[]>(() => {
    const board = this.board();

    if (!board) {
      return [];
    }

    const from = this.page() * ReceivingTabletBoardPage.RowsPerPage;

    return board.lines
      .slice(from, from + ReceivingTabletBoardPage.RowsPerPage)
      .map((line) => this.toRow(line));
  });

  protected readonly pageCount = computed(() =>
    Math.max(1, Math.ceil((this.board()?.lines.length ?? 0) / ReceivingTabletBoardPage.RowsPerPage)),
  );

  protected readonly blanks = computed(() =>
    Array.from({ length: ReceivingTabletBoardPage.RowsPerPage - this.rows().length }),
  );

  protected readonly atFirst = computed(() => this.page() === 0);
  protected readonly atLast = computed(() => this.page() >= this.pageCount() - 1);

  /** Chấm tròn chỉ trang: nhìn là biết đang ở trang nào, còn mấy trang. Phiếu
      dài quá mười trang thì thôi — một dãy chấm dài không nói thêm được gì. */
  protected readonly pageDots = computed(() => {
    const count = this.pageCount();

    return count > 1 && count <= 10 ? Array.from({ length: count }) : [];
  });

  protected readonly doneCount = computed(
    () => this.board()?.lines.filter((line) => line.remainingQuantity <= line.pendingQuantity).length ?? 0,
  );

  protected readonly allPartsDone = computed(() => {
    const board = this.board();
    return (
      !!board &&
      board.lines.length > 0 &&
      board.lines.every(
        (line) => line.remainingQuantity <= line.pendingQuantity || !!line.shortageReasonId,
      )
    );
  });

  protected readonly orderStatusKind = computed<'pending' | 'doing' | 'done'>(() => {
    const board = this.board();
    if (!board) return 'pending';
    if (board.status === 'Completed' || this.allPartsDone()) return 'done';
    if (board.receivedQuantity + board.pendingQuantity > 0) return 'doing';
    return 'pending';
  });

  protected readonly orderStatus = computed(() => {
    const board = this.board();
    if (!board) return '—';
    if (board.status === 'Completed') return 'Received';
    if (this.allPartsDone()) return 'Done';
    if (board.receivedQuantity + board.pendingQuantity > 0) return 'Receiving';
    return 'Not started';
  });

  // Chỉ mở Finish khi tất cả các part đều đã Done (đủ SL hoặc đã chọn lý do).
  protected readonly canFinish = computed(() => {
    const board = this.board();
    if (!board || !this.allPartsDone()) {
      return false;
    }
    return this.needsShortClose() ? board.canCloseShort : board.canConfirm;
  });

  protected readonly finishLabel = computed(() => 'Finish');

  /** Còn dòng thiếu: Finish sẽ là "đóng đơn dù thiếu". */
  protected readonly needsShortClose = computed(() => (this.board()?.shortLineCount ?? 0) > 0);

  protected readonly phase = computed(() => {
    const board = this.board();

    if (!board) return this.chosen() ? 'Loading…' : 'No order chosen';
    if (board.status === 'Completed') return 'Completed';

    return board.pendingQuantity > 0 ? `${board.pendingQuantity} pending confirmation` : board.statusLabel;
  });

  protected readonly padLimit = computed(() => {
    const line = this.padFor();

    return line ? line.orderedQuantity : 0;
  });

  protected readonly padLimitLabel = computed(() => {
    const line = this.padFor();

    return line ? `Ordered ${line.orderedQuantity} · received ${line.receivedQuantity}` : '';
  });

  constructor() {
    effect(() => {
      const name = this.supplierParam();

      untracked(() => {
        if (name) {
          this.supplier.set(name);
        }
      });
    });

    // Đổi đơn ở combobox chỉ đổi tham số route, component vẫn là một.
    effect(() => {
      const orderId = this.orderId();

      untracked(() => {
        this.page.set(0);
        this.board.set(null);
        this.message.set('');
        this.padFor.set(null);

        if (orderId) {
          this.reload();
        }
      });
    });

    this.loadOrders();
  }

  // ------------------------------------------------------------ dữ liệu --

  protected reload(): void {
    this.run(() => this.receiving.getBoard(this.orderId()));
  }

  private loadOrders(): void {
    this.receiving.getPendingOrders().subscribe({
      next: (orders) => {
        this.orders.set(orders);

        const current = orders.find((order) => order.purchaseOrderId === this.orderId());

        if (current) {
          this.supplier.set(current.supplierName);
        }
      },
      error: () => undefined,
    });
  }

  protected pickSupplier(event: Event): void {
    const name = (event.target as HTMLSelectElement).value;
    this.supplier.set(name);

    const current = this.orders().find((order) => order.purchaseOrderId === this.orderId());

    // Đổi sang nhà cung cấp khác thì đơn đang mở không còn thuộc danh sách:
    // bỏ chọn, nhưng giữ bộ lọc trong địa chỉ để người ở kho chọn tiếp đơn của
    // đúng nhà cung cấp đó.
    if (current && name && current.supplierName !== name) {
      void this.router.navigate(['/receiving/tablet'], { queryParams: { supplier: name } });
    }
  }

  protected openOrder(event: Event): void {
    const id = Number((event.target as HTMLSelectElement).value);

    if (id === this.orderId()) {
      return;
    }

    // Về lại mục trống là bỏ chọn đơn, bảng trắng chờ chọn đơn khác.
    void this.router.navigate(id ? ['/receiving/tablet', id] : ['/receiving/tablet']);
  }

  // ------------------------------------------------------------ thao tác --

  protected stepPage(delta: number): void {
    this.page.set(Math.min(Math.max(this.page() + delta, 0), this.pageCount() - 1));
  }

  protected openPad(row: ReceivingRow): void {
    if (row.canEdit) {
      this.message.set('');
      this.padFor.set(row.line);
    }
  }

  protected closePad(): void {
    this.padFor.set(null);
  }

  protected step(row: ReceivingRow, delta: number): void {
    const next = Math.min(Math.max(row.actual + delta, row.line.receivedQuantity), row.limit);

    if (next !== row.actual) {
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

  protected fillLine(row: ReceivingRow): void {
    if (row.canEdit && row.limit > row.actual) {
      this.setActual(row.line, row.limit);
    }
  }

  private setActual(line: ReceivingLine, quantity: number): void {
    this.run(() =>
      this.receiving.setLineActualQuantity(this.orderId(), line.purchaseOrderDetailId, quantity),
    );
  }

  protected setReason(line: ReceivingLine, reasonId: number | null): void {
    if (reasonId !== line.shortageReasonId) {
      this.run(() =>
        this.receiving.setLineShortageReason(this.orderId(), line.purchaseOrderDetailId, reasonId),
      );
    }
  }

  protected finish(): void {
    const board = this.board();

    if (!board) {
      return;
    }

    if (!this.canFinish()) {
      this.message.set('All parts must be Done before finishing this purchase order.');
      return;
    }

    this.confirmReceipt(this.needsShortClose(), null);
  }

  private confirmReceipt(closeShort: boolean, notes: string | null): void {
    this.busy.set(true);

    this.receiving.confirm(this.orderId(), null, notes, closeShort).subscribe({
      next: () => {
        this.busy.set(false);
        this.reload();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set(toApiError(error).message);
      },
    });
  }

  protected signOut(): void {
    this.auth.logout('/receiving/tablet');
  }

  // -------------------------------------------------------------- nội bộ --

  private toRow(line: ReceivingLine): ReceivingRow {
    // "Actual" của màn nhận hàng là tổng đã nhận: phần đã chốt cộng phần đang
    // chờ chốt. Người ở kho đếm thùng, không quan tâm hai bước của hệ thống.
    const actual = line.receivedQuantity + line.pendingQuantity;
    const canEdit = this.open() && !this.posted();

    const statusKind =
      actual >= line.orderedQuantity || !!line.shortageReasonId
        ? 'done'
        : canEdit || actual > 0
          ? 'doing'
          : 'pending';

    return {
      line,
      actual,
      canEdit,
      statusKind,
      limit: line.orderedQuantity,
      status: {
        done: 'Done',
        short: 'Done',
        doing: 'Receiving',
        pending: 'Not started',
      }[statusKind],
      limitLabel: `Ordered ${line.orderedQuantity}`,
      canReason: canEdit && actual < line.orderedQuantity,
    };
  }

  private ask(data: ReasonDialogData) {
    return this.dialog.open(ReasonDialog, { data }).afterClosed();
  }

  private run(call: () => Observable<ReceivingBoard>): void {
    this.busy.set(true);

    call().subscribe({
      next: (board) => {
        this.busy.set(false);
        this.board.set(board);
        this.message.set('');

        if (this.page() > this.pageCount() - 1) {
          this.page.set(this.pageCount() - 1);
        }
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set(toApiError(error).message);

        this.receiving.getBoard(this.orderId()).subscribe({
          next: (board) => this.board.set(board),
          error: () => undefined,
        });
      },
    });
  }
}
