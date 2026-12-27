import { Component, inject, signal } from '@angular/core';
import { MatDialogRef, MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { ShortageReason, ShortageReasonScope } from '../../core/models/master-data.models';
import { ShortageReasonLookupService } from '../../core/services/shortage-reason-lookup.service';

export interface BarcodeReasonDialogData {
  /** Mã vật tư của dòng đang chọn lý do, để tiêu đề nói rõ đang nói về cái gì. */
  materialCode: string;
  /** Số thực tế đã lấy / đã nhận. */
  actualQuantity: number;
  /** Số yêu cầu / số đặt. */
  requiredQuantity: number;
  uomCode: string;
  scope: ShortageReasonScope;
  /** Lý do đang chọn, để đánh dấu và để hiện nút bỏ chọn. */
  currentReasonId: number | null;
}

/**
 * Hộp chọn lý do chênh lệch cho máy quét cầm tay.
 *
 * Màn 4-5 inch và người dùng đeo găng, nên đây là danh sách nút cao chứ không
 * phải dropdown gốc: mỗi lý do một hàng bấm được cả hàng. Danh sách lấy từ
 * master Shortage Reasons theo đúng phạm vi của màn, nên Admin thêm lý do là
 * máy quét thấy ngay, không phải sửa code.
 *
 * Trả về: `undefined` khi người dùng đóng hộp, `null` khi bỏ chọn lý do, hoặc
 * id lý do vừa chọn.
 */
@Component({
  selector: 'app-barcode-reason-dialog',
  imports: [MatDialogModule, MatIconModule],
  template: `
    <div class="brd">
      <div class="brd__head">
        <mat-icon class="brd__warn">report_problem</mat-icon>
        <div class="brd__heading">
          <h2 class="brd__title">Choose Shortage Reason</h2>
          <p class="brd__sub">
            Actual quantity ({{ data.actualQuantity }}) &lt; Required ({{ data.requiredQuantity }})
            {{ data.uomCode }} · {{ data.materialCode }}
          </p>
        </div>
        <button type="button" class="brd__x" (click)="close()" aria-label="Close">
          <mat-icon>close</mat-icon>
        </button>
      </div>

      <div class="brd__list">
        @if (loading()) {
          <p class="brd__empty">Loading reasons…</p>
        } @else if (reasons().length === 0) {
          <p class="brd__empty">No shortage reasons configured for this screen.</p>
        }

        @for (reason of reasons(); track reason.id; let i = $index) {
          <button
            type="button"
            class="brd__item"
            [class.brd__item--on]="reason.id === data.currentReasonId"
            (click)="pick(reason)"
          >
            <mat-icon>{{ icon(i) }}</mat-icon>
            <span class="brd__text">{{ reason.nameVi }} / {{ reason.nameEn }}</span>
            @if (reason.id === data.currentReasonId) {
              <mat-icon class="brd__tick">check_circle</mat-icon>
            }
          </button>
        }

        @if (data.currentReasonId != null) {
          <button type="button" class="brd__item brd__item--clear" (click)="clear()">
            <mat-icon>backspace</mat-icon>
            <span class="brd__text">Clear reason</span>
          </button>
        }
      </div>

      <button type="button" class="brd__cancel" (click)="close()">Cancel / Close</button>
    </div>
  `,
  styles: `
    .brd {
      display: flex;
      flex-direction: column;
      max-height: 78vh;
    }
    .brd__head {
      display: flex;
      align-items: flex-start;
      gap: 10px;
      padding: 18px 16px 12px;
      border-bottom: 1px solid var(--mms-border);
    }
    .brd__warn {
      color: #b45309;
      flex-shrink: 0;
    }
    .brd__heading {
      flex: 1;
      min-width: 0;
    }
    .brd__title {
      margin: 0;
      font-size: 20px;
      font-weight: 800;
      color: var(--mms-text);
    }
    .brd__sub {
      margin: 4px 0 0;
      font-size: 13px;
      color: var(--mms-text-secondary);
    }
    .brd__x {
      flex-shrink: 0;
      border: 0;
      background: transparent;
      color: var(--mms-text-secondary);
      padding: 2px;
      line-height: 0;
    }
    .brd__list {
      flex: 1;
      overflow-y: auto;
      padding: 4px 0;
    }
    .brd__item {
      display: flex;
      align-items: center;
      gap: 12px;
      width: 100%;
      min-height: 60px;
      padding: 10px 16px;
      border: 0;
      border-bottom: 1px solid var(--mms-border);
      background: transparent;
      color: var(--mms-text);
      font: inherit;
      font-size: 16px;
      text-align: left;
    }
    .brd__item mat-icon {
      flex-shrink: 0;
      color: var(--mms-text-secondary);
    }
    .brd__item--on {
      background: #e7f6ec;
      color: #14532d;
      font-weight: 700;
    }
    .brd__item--on mat-icon {
      color: #15803d;
    }
    .brd__item--clear {
      color: #b91c1c;
    }
    .brd__item--clear mat-icon {
      color: #b91c1c;
    }
    .brd__text {
      flex: 1;
      min-width: 0;
    }
    .brd__tick {
      flex-shrink: 0;
    }
    .brd__empty {
      padding: 20px 16px;
      color: var(--mms-text-secondary);
    }
    .brd__cancel {
      margin: 12px 16px 16px;
      height: 54px;
      border-radius: 12px;
      border: 1.5px solid var(--mms-border-strong);
      background: var(--mms-surface);
      color: var(--mms-text);
      font: inherit;
      font-size: 17px;
      font-weight: 700;
    }
  `,
})
export class BarcodeReasonDialog {
  private static readonly Icons = [
    'inventory_2',
    'report_problem',
    'qr_code_2',
    'search_off',
    'chat',
    'local_shipping',
    'rule',
    'schedule',
  ];

  private readonly lookup = inject(ShortageReasonLookupService);
  private readonly ref = inject<MatDialogRef<BarcodeReasonDialog, number | null | undefined>>(
    MatDialogRef,
  );

  protected readonly data = inject<BarcodeReasonDialogData>(MAT_DIALOG_DATA);
  protected readonly reasons = signal<ShortageReason[]>([]);
  protected readonly loading = signal(true);

  constructor() {
    this.lookup.forScope(this.data.scope).subscribe({
      next: (rows) => {
        this.reasons.set(rows);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }

  protected icon(index: number): string {
    return BarcodeReasonDialog.Icons[index % BarcodeReasonDialog.Icons.length];
  }

  protected pick(reason: ShortageReason): void {
    this.ref.close(reason.id);
  }

  protected clear(): void {
    this.ref.close(null);
  }

  protected close(): void {
    this.ref.close(undefined);
  }
}
