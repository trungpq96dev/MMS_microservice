import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';

export interface ReasonDialogData {
  title: string;
  message?: string;
  /** Rejecting and cancelling require a reason; approving does not. */
  reasonRequired: boolean;
  reasonLabel: string;
  confirmLabel: string;
  danger?: boolean;
}

/** Confirmation dialog with a reason textarea, shared across approve / reject / cancel flows. */
@Component({
  selector: 'app-reason-dialog',
  imports: [
    FormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatIconModule,
  ],
  template: `
    <h2 mat-dialog-title>{{ data.title }}</h2>

    <mat-dialog-content>
      @if (data.message) {
        <p class="message">{{ data.message }}</p>
      }

      <mat-form-field appearance="outline" class="full">
        <mat-label>{{ data.reasonLabel }}</mat-label>
        <textarea
          matInput
          rows="3"
          [(ngModel)]="reason"
          [errorStateMatcher]="errorMatcher"
          (ngModelChange)="touched.set(true)"
          [placeholder]="data.reasonRequired ? 'Required' : 'Optional'"
        ></textarea>
        @if (showError()) {
          <mat-error>Please enter a reason.</mat-error>
        }
      </mat-form-field>
    </mat-dialog-content>

    <mat-dialog-actions align="end">
      <button mat-button type="button" (click)="cancel()">Close</button>
      <button
        mat-flat-button
        type="button"
        [color]="data.danger ? 'warn' : 'primary'"
        (click)="confirm()"
      >
        {{ data.confirmLabel }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .message {
      margin: 0 0 16px;
      color: var(--mat-sys-on-surface-variant);
    }
    .full {
      width: min(460px, 70vw);
    }
  `,
})
export class ReasonDialog {
  readonly data = inject<ReasonDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef = inject(MatDialogRef<ReasonDialog, string | null | undefined>);

  reason = '';
  readonly touched = signal(false);

  /** mat-error chỉ hiện khi ô ở trạng thái lỗi; ô này không có validator nên phải tự báo. */
  readonly errorMatcher = { isErrorState: () => this.showError() };

  showError(): boolean {
    return this.data.reasonRequired && this.touched() && this.reason.trim().length === 0;
  }

  confirm(): void {
    this.touched.set(true);

    if (this.data.reasonRequired && this.reason.trim().length === 0) {
      return;
    }

    this.dialogRef.close(this.reason.trim() || null);
  }

  cancel(): void {
    // undefined = dialog dismissed, distinct from null = confirmed without a reason.
    this.dialogRef.close(undefined);
  }
}
