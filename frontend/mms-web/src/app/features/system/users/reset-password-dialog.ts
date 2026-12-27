import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { UserAdmin } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { UsersService } from '../../../core/services/users.service';

@Component({
  selector: 'app-reset-password-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSlideToggleModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
  ],
  template: `
    <h2 mat-dialog-title>Reset Password</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <p class="muted">
        Account: <strong>{{ user.userName }}</strong> ({{ user.fullName }}). All existing login sessions will be revoked.
      </p>

      <form [formGroup]="form" class="stack" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>New Password</mat-label>
          <input matInput type="password" formControlName="newPassword" autocomplete="new-password" />
          @if (form.controls.newPassword.hasError('required')) {
            <mat-error>New password is required.</mat-error>
          } @else if (form.controls.newPassword.hasError('minlength')) {
            <mat-error>Minimum 6 characters.</mat-error>
          }
        </mat-form-field>

        <mat-slide-toggle formControlName="mustChangePassword">
          Require password change on next sign-in
        </mat-slide-toggle>

        @if (errorMessage(); as message) {
          <div class="dialog-error">
            <mat-icon>error_outline</mat-icon>
            <span>{{ message }}</span>
          </div>
        }
      </form>
    </mat-dialog-content>

    <mat-dialog-actions align="end">
      <button mat-button type="button" (click)="cancel()" [disabled]="saving()">Cancel</button>
      <button mat-flat-button color="primary" type="button" (click)="save()" [disabled]="saving()">
        Reset Password
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .stack {
      display: flex;
      flex-direction: column;
      gap: 12px;
      min-width: min(420px, 80vw);
      padding-top: 8px;
    }
    .dialog-error {
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 10px 14px;
      border-radius: 8px;
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
      font-size: 14px;
    }
  `,
})
export class ResetPasswordDialog {
  private readonly fb = inject(FormBuilder);
  private readonly users = inject(UsersService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<ResetPasswordDialog, boolean>);
  readonly user = inject<UserAdmin>(MAT_DIALOG_DATA);

  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    newPassword: ['', [Validators.required, Validators.minLength(6), Validators.maxLength(128)]],
    mustChangePassword: [true],
  });

  save(): void {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);

    const v = this.form.getRawValue();
    this.users.resetPassword(this.user.id, v).subscribe({
      next: () => {
        this.notifications.success(`Password reset for ${this.user.userName}.`);
        this.dialogRef.close(true);
      },
      error: (err: unknown) => {
        this.saving.set(false);
        this.errorMessage.set(toApiError(err).message);
      },
    });
  }

  cancel(): void {
    this.dialogRef.close(false);
  }
}
