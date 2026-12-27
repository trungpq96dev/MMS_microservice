import { Component, computed, inject, input, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { Router } from '@angular/router';
import { Observable } from 'rxjs';
import { ReceivingBoard, ReceivingLine } from '../../../core/models/purchasing.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { ReceivingService } from '../../../core/services/purchasing.service';
import { InboundRequestsService } from '../../../core/services/inbound-requests.service';
import { CodeScanner } from '../../../shared/components/code-scanner';
import { BarcodeReasonDialog, BarcodeReasonDialogData } from '../../../shared/barcode/barcode-reason-dialog';
import { partScanStep, sameMaterialCode } from '../../../shared/barcode/part-scan';
import { newUuid } from '../../../core/utils/uuid';

/**
 * Màn nhận hàng cho máy quét cầm tay — anh em song sinh của màn lấy hàng, chỉ
 * khác nguồn số liệu và phạm vi lý do.
 *
 * Màn này đi theo đúng thứ tự tay người ở cổng nhận hàng, mỗi lúc chỉ hỏi một
 * thứ:
 *
 *   1. quét mã đơn      → đúng đơn thì sang bước sau;
 *   2. quét mã part     → trúng dòng nào thì mở dòng đó ra đếm;
 *   3. quét tiếp mã ấy  → mỗi lần cộng một size (vật tư chia kiện) hoặc một
 *                         đơn vị, đủ số thì tự quay về bước quét part.
 *
 * Cách cũ đổ cả đơn ra một danh sách dài rồi bắt người ta tự tìm dòng đang cầm
 * trên tay; trên màn 4-5 inch, đeo găng, đó là cuộn tìm chứ không phải làm
 * việc. Thiếu hàng thì chọn lý do ngay trên thẻ đang mở, chọn xong cũng về
 * bước quét part — dòng đã có lý do coi như xong, không chặn nút Hoàn tất nữa.
 *
 * "Qty Actual" gộp phần đã nhập kho và phần vừa quét đang chờ chốt, vì ở cổng
 * nhận hàng người ta quan tâm "đã nhận được bao nhiêu", chứ không phải nó đang
 * nằm ở bước nào của sổ sách.
 */
@Component({
  selector: 'app-barcode-receiving-board',
  imports: [MatIconModule, CodeScanner],
  templateUrl: './barcode-receiving-board.html',
  styleUrl: '../../../shared/barcode/barcode.scss',
})
export class BarcodeReceivingBoardPage {
  private readonly receiving = inject(ReceivingService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly inboundRequests = inject(InboundRequestsService);

  /** Có khi mở bằng link sẵn mã đơn (từ màn PC), có khi vào thẳng để quét. */
  readonly id = input<string>();

  protected readonly board = signal<ReceivingBoard | null>(null);
  protected readonly busy = signal(false);

  /** 'order' = đang hỏi mã đơn; 'part' = đã có đơn, đang quét vật tư. */
  protected readonly step = signal<'order' | 'part'>('order');

  /** Dòng đang mở ra đếm; null nghĩa là đang ở màn quét part. */
  protected readonly activeDetailId = signal<number | null>(null);

  protected readonly orderId = computed(() => this.board()?.purchaseOrderId ?? 0);

  protected readonly activeLine = computed<ReceivingLine | null>(() => {
    const detailId = this.activeDetailId();

    if (detailId === null) {
      return null;
    }

    return this.board()?.lines.find((line) => line.purchaseOrderDetailId === detailId) ?? null;
  });

  /** Một lần quét ăn bao nhiêu, để hiện trước khi người ta bóp cò. */
  protected readonly stepQuantity = computed(() => {
    const line = this.activeLine();

    return line ? partScanStep(line.packingRequired, line.masterMaterialSize) : 0;
  });

  protected readonly allPartsDone = computed(() => {
    const board = this.board();

    return (
      !!board &&
      board.lines.length > 0 &&
      board.lines.every((line) => this.remainingOf(line) <= 0 || !!line.shortageReasonId)
    );
  });

  protected readonly orderStatusLabel = computed(() => {
    const board = this.board();
    if (!board) return 'Not started';
    if (board.status === 'Completed') return 'Received';
    if (this.allPartsDone()) return 'Done';
    if (board.receivedQuantity + board.pendingQuantity > 0) return 'Receiving';
    return 'Not started';
  });

  protected partStatusLabel(line: ReceivingLine): string {
    if (this.remainingOf(line) <= 0 || !!line.shortageReasonId) return 'Done';
    return this.actualOf(line) > 0 ? 'Receiving' : 'Not started';
  }

  /** Chỉ mở Hoàn tất khi tất cả các part đều đã Done (đủ SL hoặc đã chọn lý do). */
  protected readonly canFinish = computed(() => {
    const board = this.board();

    if (!board || this.busy() || !board.canReceive || !this.allPartsDone()) {
      return false;
    }

    return board.canConfirm || board.canCloseShort;
  });

  constructor() {
    queueMicrotask(() => {
      const id = Number(this.id());

      if (Number.isFinite(id) && id > 0) {
        this.step.set('part');
        this.run(this.receiving.getBoard(id));
      }
    });
  }

  /** Còn phải nhận bao nhiêu, đã trừ cả phần vừa quét đang chờ chốt. */
  protected remainingOf(line: ReceivingLine): number {
    return line.remainingQuantity - line.pendingQuantity;
  }

  protected actualOf(line: ReceivingLine): number {
    return line.receivedQuantity + line.pendingQuantity;
  }

  protected isSettled(line: ReceivingLine): boolean {
    return this.remainingOf(line) <= 0 || !!line.shortageReasonId;
  }

  protected reasonText(line: ReceivingLine): string {
    if (line.shortageReasonNameVi) {
      return line.shortageReasonNameVi;
    }

    return line.shortageReasonName ?? 'Choose reason...';
  }

  // ------------------------------------------------------- bước quét đơn --

  /** Quét tem IN-: tra phiếu nhập kho rồi mở đúng phiếu đó. */
  private openInboundRequest(code: string): void {
    this.busy.set(true);

    this.inboundRequests.search({ page: 1, pageSize: 5, requestNumber: code }).subscribe({
      next: (res) => {
        this.busy.set(false);

        const match =
          res.items.find((r) => r.requestNumber.toUpperCase() === code.toUpperCase()) ?? null;

        if (!match) {
          this.notifications.error(`No inbound request found for "${code}".`);
          return;
        }

        this.router.navigate(['/inbound-requests'], { queryParams: { request: match.requestNumber } });
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }


  protected onOrderScanned(poNumber: string): void {
    const code = poNumber.trim();

    // Tem đơn mua (PO-) và tem yêu cầu nhập kho (IN-) nằm lẫn nhau ở cổng nhận
    // hàng, nhưng chỉ PO mới chạy luồng quét từng part. Mã IN- đưa thẳng sang
    // màn Inbound Requests thay vì trả về "không tìm thấy đơn mua".
    if (/^IN-/i.test(code)) {
      this.openInboundRequest(code);
      return;
    }

    this.busy.set(true);

    this.receiving.resolve(poNumber).subscribe({
      next: (board) => {
        this.busy.set(false);

        if (!board.canReceive) {
          // Vẫn cho thấy đơn vừa quét: biết nó đã đóng khác hẳn với không biết
          // mình quét trúng cái gì.
          this.board.set(board);
          this.notifications.error(`${board.poNumber} · ${board.statusLabel}: this order cannot be received.`);
          return;
        }

        this.board.set(board);
        this.activeDetailId.set(null);
        this.step.set('part');
      },
      error: (error: unknown) => {
        this.busy.set(false);

        const failure = toApiError(error);

        // Xem chú thích cùng chỗ ở barcode-picking-board: thông báo chung cho
        // NOT_FOUND không nói mã nào hỏng, mà tem đơn mua nằm lẫn với tem kiện
        // và tem part trên cùng một tờ in.
        this.notifications.error(
          failure.status === 404
            ? `No purchase order found for "${poNumber}". Scan the order QR (PO-…), not a part or package label.`
            : failure.message,
        );
      },
    });
  }

  // ------------------------------------------------- bước quét part / đếm --

  /**
   * Một đường vào duy nhất cho mọi lần quét mã part, kể cả khi đang mở sẵn một
   * dòng khác: quét trúng mã nào thì mở mã ấy ra rồi cộng luôn. Bắt bấm "quay
   * lại" trước khi quét dòng khác là thêm một thao tác cho ngón tay đeo găng,
   * đổi lại không được gì.
   */
  protected onPartScanned(code: string): void {
    const board = this.board();

    if (!board) {
      return;
    }

    const line = board.lines.find((row) => sameMaterialCode(code, row.materialCode));

    if (!line) {
      this.notifications.error(`Part ${code.trim()} is not in order ${board.poNumber}.`);
      return;
    }

    if (this.remainingOf(line) <= 0) {
      this.activeDetailId.set(line.purchaseOrderDetailId);
      this.notifications.warning(
        `${line.materialCode} is already complete (${this.actualOf(line)}/${line.orderedQuantity}).`,
      );
      return;
    }

    this.activeDetailId.set(line.purchaseOrderDetailId);
    this.countScan(line);
  }

  /** Chạm vào một dòng trong danh sách: mở ra xem, không tính là một lần quét. */
  protected select(line: ReceivingLine): void {
    this.activeDetailId.set(line.purchaseOrderDetailId);
  }

  private countScan(line: ReceivingLine): void {
    this.busy.set(true);

    this.receiving
      .scanPart(this.orderId(), {
        scanId: newUuid(),
        materialCode: line.materialCode,
        clientScannedAt: new Date().toISOString(),
        note: null,
      })
      .subscribe({
        next: (board) => {
          this.busy.set(false);
          this.board.set(board);

          const after = board.lines.find(
            (row) => row.purchaseOrderDetailId === line.purchaseOrderDetailId,
          );

          if (after && this.remainingOf(after) <= 0) {
            this.notifications.success(
              `Completed ${after.materialCode}: ${this.actualOf(after)}/${after.orderedQuantity}.`,
            );
            this.activeDetailId.set(null);
          }
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.notifications.error(toApiError(error).message);
          this.refreshSilently();
        },
      });
  }

  /** Chọn lý do xong là dòng ấy coi như xong: trả màn về chỗ quét part. */
  protected openReason(line: ReceivingLine): void {
    this.askReason(line).subscribe((reasonId) => {
      if (reasonId) {
        this.activeDetailId.set(null);
      }
    });
  }

  // ------------------------------------------------------------- kết thúc --

  protected finish(): void {
    const board = this.board();

    if (!board || !this.canFinish()) {
      return;
    }

    if (!this.canFinish()) {
      this.notifications.error('All parts must be Done before finishing.');
      return;
    }

    const short = board.lines.some((line) => this.remainingOf(line) > 0);
    this.confirm(short && board.canCloseShort);
  }

  /**
   * Nút lùi một bước, không phải nút thoát: đang đếm thì về màn quét part,
   * đang quét part thì về màn quét đơn. Người quét nhầm đơn cần đường lùi,
   * và trên máy quét cầm tay thì nút này là đường duy nhất.
   */
  protected back(): void {
    if (this.activeDetailId() !== null) {
      this.activeDetailId.set(null);
      return;
    }

    if (this.step() === 'part' && !this.id()) {
      this.board.set(null);
      this.step.set('order');
      return;
    }

    void this.router.navigate(['/barcode-receiving']);
  }

  private confirm(closeShort: boolean): void {
    this.busy.set(true);

    // Đóng đơn khi không còn kiện nào chờ chốt thì Backend không lập phiếu nhập
    // mới, nó trả lại phiếu gần nhất. Nói "đã lập phiếu" lúc đó là nói sai.
    const posting = (this.board()?.pendingQuantity ?? 0) > 0;

    this.receiving.confirm(this.orderId(), null, null, closeShort).subscribe({
      next: (receipt) => {
        this.busy.set(false);
        this.notifications.success(
          closeShort
            ? posting
              ? `Posted receipt ${receipt.receiptNumber} and closed order short.`
              : 'Closed order short.'
            : `Posted receipt ${receipt.receiptNumber}.`,
        );
        this.reset();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.notifications.error(toApiError(error).message);
        this.refreshSilently();
      },
    });
  }

  /** Xong một đơn là quay về ô quét mã đơn, sẵn sàng cho chuyến xe tiếp theo. */
  private reset(): void {
    this.activeDetailId.set(null);

    if (this.id()) {
      void this.router.navigate(['/barcode-receiving']);
      return;
    }

    this.board.set(null);
    this.step.set('order');
  }

  private askReason(line: ReceivingLine): Observable<number | null | undefined> {
    const data: BarcodeReasonDialogData = {
      materialCode: line.materialCode,
      actualQuantity: this.actualOf(line),
      requiredQuantity: line.orderedQuantity,
      uomCode: line.uomCode,
      scope: 'Receiving',
      currentReasonId: line.shortageReasonId ?? null,
    };

    const closed = this.dialog
      .open<BarcodeReasonDialog, BarcodeReasonDialogData, number | null | undefined>(
        BarcodeReasonDialog,
        { data, width: '94vw', maxWidth: '460px' },
      )
      .afterClosed();

    return new Observable<number | null | undefined>((subscriber) => {
      const sub = closed.subscribe((reasonId) => {
        if (reasonId === undefined || reasonId === (line.shortageReasonId ?? null)) {
          subscriber.next(reasonId);
          subscriber.complete();
          return;
        }

        this.receiving
          .setLineShortageReason(this.orderId(), line.purchaseOrderDetailId, reasonId)
          .subscribe({
            next: (board) => {
              this.board.set(board);
              this.notifications.success(
                reasonId === null
                  ? `Cleared reason for ${line.materialCode}.`
                  : `Saved reason for ${line.materialCode}.`,
              );
              subscriber.next(reasonId);
              subscriber.complete();
            },
            error: (error: unknown) => {
              this.notifications.error(toApiError(error).message);
              subscriber.next(undefined);
              subscriber.complete();
            },
          });
      });

      return () => sub.unsubscribe();
    });
  }

  private refreshSilently(): void {
    const id = this.orderId();

    if (!id) {
      return;
    }

    this.receiving.getBoard(id).subscribe({
      next: (board) => this.board.set(board),
      error: () => undefined,
    });
  }

  private run(call: Observable<ReceivingBoard>, success?: string): void {
    this.busy.set(true);

    call.subscribe({
      next: (board) => {
        this.busy.set(false);
        this.board.set(board);

        if (success) {
          this.notifications.success(success);
        }
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }
}
