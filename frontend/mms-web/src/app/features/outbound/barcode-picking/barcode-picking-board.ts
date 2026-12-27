import { Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { Router } from '@angular/router';
import { Observable } from 'rxjs';
import { PickingBoard, PickingLine } from '../../../core/models/picking.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { PickingRealtimeService } from '../../../core/services/picking-realtime.service';
import { PickingService } from '../../../core/services/picking.service';
import { CodeScanner } from '../../../shared/components/code-scanner';
import { BarcodeReasonDialog, BarcodeReasonDialogData } from '../../../shared/barcode/barcode-reason-dialog';
import { partScanStep, sameMaterialCode } from '../../../shared/barcode/part-scan';
import { newUuid } from '../../../core/utils/uuid';

/**
 * Màn lấy hàng cho máy quét cầm tay.
 *
 * Cùng API, cùng quyền với màn Picking trong menu; khác ở chỗ trình bày và ở
 * nhịp làm việc. Màn này đi ba bước, mỗi lúc chỉ hỏi một thứ:
 *
 *   1. quét mã phiếu    → nhận luôn phiếu về mình (claim), rồi sang bước sau;
 *   2. quét mã part     → trúng dòng nào thì mở dòng đó ra đếm;
 *   3. quét tiếp mã ấy  → mỗi lần cộng một size (vật tư chia kiện) hoặc một
 *                         đơn vị, đủ số thì tự quay về bước quét part.
 *
 * "Qty Actual" chỉ đọc vì con số ấy do máy quét sinh ra, và lý do chênh lệch
 * chọn qua một hộp nút to thay vì dropdown gốc — ngón tay đeo găng không bấm
 * trúng dropdown. Chọn lý do xong thì dòng ấy coi như xong và màn trả về bước
 * quét part, y như khi lấy đủ.
 */
@Component({
  selector: 'app-barcode-picking-board',
  imports: [MatIconModule, CodeScanner],
  templateUrl: './barcode-picking-board.html',
  styleUrl: '../../../shared/barcode/barcode.scss',
})
export class BarcodePickingBoardPage {
  private readonly picking = inject(PickingService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly realtime = inject(PickingRealtimeService);
  private readonly destroyRef = inject(DestroyRef);

  /** Có khi mở bằng link sẵn mã phiếu (từ màn PC), có khi vào thẳng để quét. */
  readonly id = input<string>();

  protected readonly board = signal<PickingBoard | null>(null);
  protected readonly busy = signal(false);

  /** 'order' = đang hỏi mã phiếu; 'part' = đã giữ phiếu, đang quét vật tư. */
  protected readonly step = signal<'order' | 'part'>('order');

  /** Dòng đang mở ra đếm; null nghĩa là đang ở màn quét part. */
  protected readonly activeDetailId = signal<number | null>(null);

  private unwatch: (() => void) | null = null;

  protected readonly requestId = computed(() => this.board()?.issueRequestId ?? 0);

  protected readonly canScan = computed(() => {
    const board = this.board();

    return !!board?.session?.isActive && !!board.session.isMine && !board.transaction;
  });

  protected readonly activeLine = computed<PickingLine | null>(() => {
    const detailId = this.activeDetailId();

    if (detailId === null) {
      return null;
    }

    return this.board()?.lines.find((line) => line.issueRequestDetailId === detailId) ?? null;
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
      board.lines.every((line) => line.isComplete || !!line.shortageReasonId)
    );
  });

  protected readonly orderStatusLabel = computed(() => {
    const board = this.board();
    if (!board) return 'Not started';
    if (board.transaction) return 'Issued';
    if (this.allPartsDone()) return 'Done';
    if (this.canScan() || board.session?.isActive || board.lines.some((l) => l.scannedQuantity > 0)) {
      return 'Picking';
    }
    return 'Not started';
  });

  protected partStatusLabel(line: PickingLine): string {
    if (line.isComplete || !!line.shortageReasonId) return 'Done';
    return line.scannedQuantity > 0 ? 'Picking' : 'Not started';
  }

  /** Chỉ mở Hoàn tất khi tất cả các part đều đã Done (đủ SL hoặc đã chọn lý do). */
  protected readonly canFinish = computed(() => {
    const board = this.board();

    if (!board || this.busy() || !this.canScan() || !this.allPartsDone()) {
      return false;
    }

    return board.canComplete || board.canCloseShort;
  });

  constructor() {
    queueMicrotask(() => {
      const id = Number(this.id());

      if (Number.isFinite(id) && id > 0) {
        this.step.set('part');
        this.run(this.picking.getBoard(id));
        this.watch(id);
      }
    });

    this.destroyRef.onDestroy(() => this.unwatch?.());
  }

  protected isSettled(line: PickingLine): boolean {
    return line.isComplete || !!line.shortageReasonId;
  }

  protected reasonText(line: PickingLine): string {
    if (line.shortageReasonNameVi) {
      return line.shortageReasonNameVi;
    }

    return line.shortageReasonName ?? 'Choose reason...';
  }

  // ------------------------------------------------------ bước quét phiếu --

  /**
   * Quét mã phiếu là nhận việc luôn, không hỏi lại.
   *
   * Màn cũ tách "xem phiếu" và "nhận phiếu" thành hai lần bấm. Ở đây người
   * đang đứng trước kệ với máy quét trên tay: đã quét mã phiếu thì đúng là họ
   * định lấy hàng cho phiếu đó. Phiếu do người khác giữ thì server từ chối, và
   * đó mới là lúc cần nói ra.
   */
  protected onOrderScanned(requestNumber: string): void {
    this.busy.set(true);

    this.picking.claim(requestNumber).subscribe({
      next: (board) => {
        this.busy.set(false);
        this.board.set(board);
        this.activeDetailId.set(null);
        this.step.set('part');
        this.watch(board.issueRequestId);
      },
      error: (error: unknown) => {
        this.busy.set(false);

        const failure = toApiError(error);

        // 404 ở bước này gần như luôn là quét nhầm loại tem: tem part và tem
        // kiện nằm cùng một tờ in với tem phiếu. Thông báo chung cho mã
        // NOT_FOUND không nói mã nào hỏng, nên người quét đứng ở kệ không biết
        // mình vừa làm gì sai. Nhắc lại đúng chuỗi vừa đọc được.
        this.notifications.error(
          failure.status === 404
            ? `No issue request found for "${requestNumber}". Scan the request QR (IR-…), not a part or package label.`
            : failure.message,
        );
      },
    });
  }

  // ------------------------------------------------- bước quét part / đếm --

  /**
   * Một đường vào duy nhất cho mọi lần quét mã part, kể cả khi đang mở sẵn một
   * dòng khác: quét trúng mã nào thì mở mã ấy ra rồi cộng luôn.
   */
  protected onPartScanned(code: string): void {
    const board = this.board();

    if (!board) {
      return;
    }

    const line = board.lines.find((row) => sameMaterialCode(code, row.materialCode));

    if (!line) {
      this.notifications.error(`Part ${code.trim()} is not in request ${board.requestNumber}.`);
      return;
    }

    this.activeDetailId.set(line.issueRequestDetailId);

    if (line.isComplete) {
      this.notifications.warning(
        `${line.materialCode} is already complete (${line.scannedQuantity}/${line.requestedQuantity}).`,
      );
      return;
    }

    this.countScan(line);
  }

  /** Chạm vào một dòng trong danh sách: mở ra xem, không tính là một lần quét. */
  protected select(line: PickingLine): void {
    this.activeDetailId.set(line.issueRequestDetailId);
  }

  private countScan(line: PickingLine): void {
    this.busy.set(true);

    this.picking
      .scanPart(this.requestId(), {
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
            (row) => row.issueRequestDetailId === line.issueRequestDetailId,
          );

          if (after?.isComplete) {
            this.notifications.success(
              `Completed ${after.materialCode}: ${after.scannedQuantity}/${after.requestedQuantity}.`,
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
  protected openReason(line: PickingLine): void {
    if (line.isComplete || line.scannedQuantity >= line.requestedQuantity) {
      return;
    }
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

    const allowShort = !board.canComplete && board.canCloseShort;
    this.run(this.picking.complete(this.requestId(), allowShort, null), 'Goods issued.', true);
  }

  /**
   * Nút lùi một bước, không phải nút thoát: đang đếm thì về màn quét part,
   * đang quét part thì về màn quét phiếu. Rời phiếu cũng là thả nó ra cho
   * người khác — giữ một phiếu mình không làm nữa là khoá hàng của đồng nghiệp.
   */
  protected back(): void {
    if (this.activeDetailId() !== null) {
      this.activeDetailId.set(null);
      return;
    }

    const id = this.requestId();

    if (id && this.canScan()) {
      this.busy.set(true);
      this.picking.release(id, null).subscribe({
        next: () => {
          this.busy.set(false);
          this.reset();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.notifications.error(toApiError(error).message);
        },
      });
      return;
    }

    this.reset();
  }

  /** Xong một phiếu là quay về ô quét mã phiếu, sẵn sàng cho phiếu tiếp theo. */
  private reset(): void {
    this.activeDetailId.set(null);
    this.unwatch?.();
    this.unwatch = null;

    if (this.id()) {
      void this.router.navigate(['/barcode-picking']);
      return;
    }

    this.board.set(null);
    this.step.set('order');
  }

  private watch(requestId: number): void {
    this.unwatch?.();
    this.unwatch = this.realtime.watch(requestId, () => this.refreshSilently());
  }

  private askReason(line: PickingLine): Observable<number | null | undefined> {
    const data: BarcodeReasonDialogData = {
      materialCode: line.materialCode,
      actualQuantity: line.scannedQuantity,
      requiredQuantity: line.requestedQuantity,
      uomCode: line.uomCode,
      scope: 'Picking',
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
        // undefined = đóng hộp mà không chọn gì.
        if (reasonId === undefined || reasonId === (line.shortageReasonId ?? null)) {
          subscriber.next(reasonId);
          subscriber.complete();
          return;
        }

        this.picking
          .setLineShortageReason(this.requestId(), line.issueRequestDetailId, reasonId)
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
    const id = this.requestId();

    if (this.busy() || !id) {
      return;
    }

    this.picking.getBoard(id).subscribe({
      next: (board) => this.board.set(board),
      error: () => undefined,
    });
  }

  private run(call: Observable<PickingBoard>, success?: string, thenReset = false): void {
    this.busy.set(true);

    call.subscribe({
      next: (board) => {
        this.busy.set(false);
        this.board.set(board);

        if (success) {
          this.notifications.success(success);
        }

        if (thenReset) {
          this.reset();
        }
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }
}
