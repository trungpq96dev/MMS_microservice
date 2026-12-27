import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { DepartmentBudget } from '../../../core/models/budget.models';

export interface AdjustBudgetDialogResult {
  /** Dương là cấp thêm, âm là thu bớt. Backend nhận đúng số có dấu này. */
  amount: number;
  reason: string;
}

/**
 * Cấp thêm hoặc thu bớt ngân sách của một phòng ban (spec 2.2 — trách nhiệm của
 * Accounting).
 *
 * Tách dấu ra thành hai nút thay vì bắt gõ số âm: người dùng gõ "-5000000" nhầm
 * thành "5000000" là chuyện xảy ra thật, và hai thao tác này ngược hẳn nhau.
 * Số dư sau điều chỉnh hiện ngay để thấy trước hậu quả trước khi bấm.
 */
@Component({
  selector: 'app-adjust-budget-dialog',
  imports: [
    FormsModule,
    DecimalPipe,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatButtonToggleModule,
  ],
  template: `
    <h2 mat-dialog-title>Adjust Budget</h2>

    <mat-dialog-content>
      <p class="dept">
        {{ data.departmentName }} · Period {{ data.budgetPeriodCode }}
      </p>

      <mat-button-toggle-group
        [ngModel]="direction()"
        (ngModelChange)="direction.set($event)"
        hideSingleSelectionIndicator
        class="direction"
      >
        <mat-button-toggle value="increase">Increase</mat-button-toggle>
        <mat-button-toggle value="decrease">Decrease</mat-button-toggle>
      </mat-button-toggle-group>

      <mat-form-field appearance="outline" class="full">
        <mat-label>Amount</mat-label>
        <input
          matInput
          type="number"
          min="1"
          [ngModel]="amount()"
          (ngModelChange)="amount.set($event)"
          (blur)="touched.set(true)"
        />
        <span matTextSuffix>₫</span>
        @if (touched() && amount() <= 0) {
          <mat-error>Amount must be greater than 0.</mat-error>
        }
      </mat-form-field>

      <mat-form-field appearance="outline" class="full">
        <mat-label>Adjustment Reason</mat-label>
        <textarea
          matInput
          rows="3"
          [ngModel]="reason()"
          (ngModelChange)="reason.set($event)"
          (blur)="touched.set(true)"
          placeholder="Required — recorded in the budget ledger and audit log"
        ></textarea>
        @if (touched() && reason().trim().length === 0) {
          <mat-error>Please enter a reason.</mat-error>
        }
      </mat-form-field>

      <dl class="preview">
        <div>
          <dt>Currently Available</dt>
          <dd>{{ data.availableAmount | number: '1.0-0' }} ₫</dd>
        </div>
        <div [class.preview--bad]="availableAfter() < 0">
          <dt>After Adjustment</dt>
          <dd>{{ availableAfter() | number: '1.0-0' }} ₫</dd>
        </div>
      </dl>

      @if (availableAfter() < 0) {
        <p class="warn">
          Available balance cannot be negative: reserved and used amounts must remain backed
          by budget. The server will reject this reduction.
        </p>
      }
    </mat-dialog-content>

    <mat-dialog-actions align="end">
      <button mat-button type="button" (click)="cancel()">Close</button>
      <button mat-flat-button type="button" [disabled]="!valid()" (click)="confirm()">
        Save Adjustment
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .dept {
      margin: 0 0 16px;
      font-weight: 500;
    }
    .direction {
      margin-bottom: 16px;
    }
    .full {
      width: min(420px, 70vw);
    }
    .preview {
      margin: 4px 0 0;
      display: grid;
      gap: 4px;
    }
    .preview > div {
      display: flex;
      justify-content: space-between;
      gap: 16px;
    }
    .preview dt,
    .preview dd {
      margin: 0;
    }
    .preview dt {
      color: var(--mat-sys-on-surface-variant);
    }
    .preview dd {
      font-variant-numeric: tabular-nums;
    }
    .preview--bad dd {
      color: var(--mat-sys-error);
      font-weight: 600;
    }
    .warn {
      margin: 12px 0 0;
      color: var(--mat-sys-error);
      font-size: 0.85rem;
    }
  `,
})
export class AdjustBudgetDialog {
  readonly data = inject<DepartmentBudget>(MAT_DIALOG_DATA);
  private readonly dialogRef =
    inject<MatDialogRef<AdjustBudgetDialog, AdjustBudgetDialogResult | undefined>>(MatDialogRef);

  readonly direction = signal<'increase' | 'decrease'>('increase');
  readonly amount = signal(0);
  readonly reason = signal('');
  readonly touched = signal(false);

  readonly signedAmount = computed(() =>
    this.direction() === 'increase' ? this.amount() : -this.amount(),
  );

  readonly availableAfter = computed(() => this.data.availableAmount + this.signedAmount());

  readonly valid = computed(() => this.amount() > 0 && this.reason().trim().length > 0);

  confirm(): void {
    this.touched.set(true);

    if (!this.valid()) {
      return;
    }

    this.dialogRef.close({ amount: this.signedAmount(), reason: this.reason().trim() });
  }

  cancel(): void {
    this.dialogRef.close(undefined);
  }
}
