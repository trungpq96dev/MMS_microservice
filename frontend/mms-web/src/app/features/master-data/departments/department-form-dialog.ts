import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of } from 'rxjs';
import { Department, UserAdmin } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { UsersService } from '../../../core/services/users.service';

@Component({
  selector: 'app-department-form-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatSlideToggleModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
  ],
  template: `
    <h2 mat-dialog-title>{{ isEdit ? 'Edit Department' : 'Add Department' }}</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <form [formGroup]="form" class="stack" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>Department Code</mat-label>
          <input matInput formControlName="code" placeholder="PROD, MAINT..." />
          @if (form.controls.code.hasError('required')) {
            <mat-error>Department code is required.</mat-error>
          } @else if (form.controls.code.hasError('pattern')) {
            <mat-error>Letters, numbers, and . _ - only</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Department Name</mat-label>
          <input matInput formControlName="name" placeholder="Production Department..." />
          @if (form.controls.name.hasError('required')) {
            <mat-error>Department name is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Department Manager (Leader)</mat-label>
          <mat-select formControlName="managerUserId">
            <mat-option [value]="null">— Unassigned —</mat-option>
            @for (u of users(); track u.id) {
              <mat-option [value]="u.id">{{ u.fullName }} ({{ u.userName }})</mat-option>
            }
          </mat-select>
        </mat-form-field>

        @if (isEdit) {
          <mat-slide-toggle formControlName="isActive">Active</mat-slide-toggle>
        }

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
        {{ isEdit ? 'Save Changes' : 'Create Department' }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .stack {
      display: flex;
      flex-direction: column;
      gap: 8px;
      min-width: min(460px, 82vw);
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
export class DepartmentFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly organization = inject(OrganizationService);
  private readonly usersService = inject(UsersService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<DepartmentFormDialog, boolean>);
  private readonly dept = inject<Department | null>(MAT_DIALOG_DATA);

  readonly isEdit = this.dept !== null;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly users = toSignal(
    this.usersService
      .searchUsers({ page: 1, pageSize: 100, isActive: true, sortBy: 'fullName', sortDir: 'asc' })
      .pipe(
        map((r) => r.items),
        catchError(() => of([] as UserAdmin[])),
      ),
    { initialValue: [] as UserAdmin[] },
  );

  readonly form = this.fb.nonNullable.group({
    code: [
      { value: this.dept?.code ?? '', disabled: this.isEdit },
      [Validators.required, Validators.maxLength(32), Validators.pattern(/^[A-Za-z0-9._-]+$/)],
    ],
    name: [this.dept?.name ?? '', [Validators.required, Validators.maxLength(128)]],
    managerUserId: [this.dept?.managerUserId ?? (null as number | null)],
    isActive: [this.dept?.isActive ?? true],
  });

  save(): void {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);

    const v = this.form.getRawValue();
    const request$ =
      this.isEdit && this.dept
        ? this.organization.updateDepartment(this.dept.id, {
            name: v.name.trim(),
            managerUserId: v.managerUserId,
            isActive: v.isActive,
            rowVersion: this.dept.rowVersion,
          })
        : this.organization.createDepartment({
            code: v.code.trim().toUpperCase(),
            name: v.name.trim(),
            managerUserId: v.managerUserId,
          });

    request$.subscribe({
      next: () => {
        this.notifications.success(
          this.isEdit ? 'Department updated.' : 'Department created.',
        );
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
