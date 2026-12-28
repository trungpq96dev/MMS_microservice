import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { BudgetAllocation } from '../../../core/models/budget.models';

export interface AllocateBudgetDialogData {
  /** Mã kỳ đã mở; null là đang mở kỳ mới nên phải chọn năm. */
  periodCode: string | null;
  year: number;
  /** Kỳ dùng để điền sẵn mức cấp, chỉ để ghi chú cho người nhập. */
  prefilledFrom: string | null;
  departments: { id: number; name: string; amount: number | null }[];
}

export interface AllocateBudgetDialogResult {
  year: number;
  allocations: BudgetAllocation[];
}

/**
 * Nhập ngân sách gốc từng phòng: lúc mở kỳ mới, hoặc cấp bù phòng còn thiếu.
 * Ô để trống nghĩa là phòng đó chưa được cấp, và có thể cấp sau.
 */
@Component({
  selector: 'app-allocate-budget-dialog',
  imports: [FormsModule, DecimalPipe, MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>
      {{ data.periodCode ? 'Allocate Budget — ' + data.periodCode : 'Open Budget Period' }}
    </h2>

    <mat-dialog-content>
      @if (!data.periodCode) {
        <mat-form-field appearance="outline" class="full">
          <mat-label>Year</mat-label>
          <input matInput type="number" min="2000" max="2100" [ngModel]="year()" (ngModelChange)="year.set($event)" />
          <mat-hint>FY{{ year() }}: 01/01/{{ year() }} – 31/12/{{ year() }}</mat-hint>
        </mat-form-field>
      }

      <p class="note">
        @if (data.prefilledFrom) {
          Amounts are prefilled from the initial budgets of {{ data.prefilledFrom }}.
        }
        Leave a department blank to allocate it later.
      </p>

      @for (department of data.departments; track department.id) {
        <mat-form-field appearance="outline" class="full" subscriptSizing="dynamic">
          <mat-label>{{ department.name }}</mat-label>
          <input
            matInput
            type="number"
            min="1"
            [ngModel]="amounts()[department.id]"
            (ngModelChange)="setAmount(department.id, $event)"
          />
          <span matTextSuffix>₫</span>
        </mat-form-field>
      }

      <p class="total">
        <span>Total</span>
        <strong>{{ total() | number: '1.0-0' }} ₫</strong>
      </p>
    </mat-dialog-content>

    <mat-dialog-actions align="end">
      <button mat-button type="button" (click)="cancel()">Close</button>
      <button mat-flat-button type="button" [disabled]="!valid()" (click)="confirm()">
        {{ data.periodCode ? 'Allocate' : 'Open Period' }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    mat-dialog-content {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }
    .full {
      width: min(420px, 70vw);
      margin-top: 6px;
    }
    .note {
      max-width: 420px;
      margin: 0;
      color: var(--mat-sys-on-surface-variant);
    }
    .total {
      display: flex;
      justify-content: space-between;
      margin: 0;
      font-variant-numeric: tabular-nums;
    }
  `,
})
export class AllocateBudgetDialog {
  readonly data = inject<AllocateBudgetDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef =
    inject<MatDialogRef<AllocateBudgetDialog, AllocateBudgetDialogResult | undefined>>(MatDialogRef);

  readonly year = signal(this.data.year);
  readonly amounts = signal<Record<number, number | null>>(
    Object.fromEntries(this.data.departments.map((d) => [d.id, d.amount])),
  );

  readonly allocations = computed<BudgetAllocation[]>(() =>
    this.data.departments
      .map((d) => ({ departmentId: d.id, amount: this.amounts()[d.id] }))
      .filter((a): a is BudgetAllocation => a.amount !== null),
  );

  readonly total = computed(() => this.allocations().reduce((sum, a) => sum + a.amount, 0));

  readonly valid = computed(
    () =>
      Number.isInteger(this.year()) &&
      this.year() >= 2000 &&
      this.year() <= 2100 &&
      this.allocations().length > 0 &&
      this.allocations().every((a) => a.amount > 0),
  );

  setAmount(departmentId: number, amount: number | null): void {
    this.amounts.update((current) => ({ ...current, [departmentId]: amount }));
  }

  confirm(): void {
    if (this.valid()) {
      this.dialogRef.close({ year: this.year(), allocations: this.allocations() });
    }
  }

  cancel(): void {
    this.dialogRef.close(undefined);
  }
}
