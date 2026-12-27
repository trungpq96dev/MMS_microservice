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
import { map } from 'rxjs';
import { Department, RoleMaster, UserAdmin } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { UsersService } from '../../../core/services/users.service';

export interface UserFormDialogData {
  user: UserAdmin | null;
  roles: RoleMaster[];
}

@Component({
  selector: 'app-user-form-dialog',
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
    <h2 mat-dialog-title>{{ isEdit ? 'Edit User' : 'Add User' }}</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <form [formGroup]="form" class="form-grid" (ngSubmit)="save()">
        <mat-form-field appearance="outline" [class.form-grid__full]="isEdit">
          <mat-label>Username</mat-label>
          <input matInput formControlName="userName" placeholder="e.g. wh.staff01" />
          @if (form.controls.userName.hasError('required')) {
            <mat-error>Username is required.</mat-error>
          } @else if (form.controls.userName.hasError('pattern')) {
            <mat-error>Letters, numbers, and . _ - only</mat-error>
          }
        </mat-form-field>

        @if (!isEdit) {
          <mat-form-field appearance="outline">
            <mat-label>Initial Password</mat-label>
            <input matInput type="password" formControlName="password" autocomplete="new-password" />
            @if (form.controls.password.hasError('required')) {
              <mat-error>Password is required.</mat-error>
            } @else if (form.controls.password.hasError('minlength')) {
              <mat-error>Minimum 6 characters.</mat-error>
            }
          </mat-form-field>
        }

        <mat-form-field appearance="outline" [class.form-grid__full]="isEdit">
          <mat-label>Full Name</mat-label>
          <input matInput formControlName="fullName" placeholder="John Doe" />
          @if (form.controls.fullName.hasError('required')) {
            <mat-error>Full name is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Email</mat-label>
          <input matInput type="email" formControlName="email" placeholder="user@company.com" />
          @if (form.controls.email.hasError('required')) {
            <mat-error>Email is required.</mat-error>
          } @else if (form.controls.email.hasError('email')) {
            <mat-error>Invalid email address.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Phone Number</mat-label>
          <input matInput formControlName="phoneNumber" placeholder="0901234567" />
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Department</mat-label>
          <mat-select formControlName="departmentId">
            <mat-option [value]="null">— No Department —</mat-option>
            @for (dept of departments(); track dept.id) {
              <mat-option [value]="dept.id">{{ dept.code }} · {{ dept.name }}</mat-option>
            }
          </mat-select>
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Job Title</mat-label>
          <input matInput formControlName="jobTitle" placeholder="e.g. Production Operator Line 1, Shift Leader..." />
        </mat-form-field>

        <mat-form-field appearance="outline" class="form-grid__full">
          <mat-label>Roles</mat-label>
          <mat-select formControlName="roleIds" multiple>
            @for (role of activeRoles; track role.id) {
              <mat-option [value]="role.id">{{ role.code }} — {{ role.name }}</mat-option>
            }
          </mat-select>
          @if (form.controls.roleIds.hasError('required')) {
            <mat-error>Select at least one role.</mat-error>
          }
        </mat-form-field>

        <div class="toggles form-grid__full">
          <mat-slide-toggle formControlName="mustChangePassword">
            Require password change on next sign-in
          </mat-slide-toggle>

          @if (isEdit) {
            <mat-slide-toggle formControlName="isActive">
              Account Active
            </mat-slide-toggle>
          }
        </div>

        @if (errorMessage(); as message) {
          <div class="dialog-error form-grid__full">
            <mat-icon>error_outline</mat-icon>
            <span>{{ message }}</span>
          </div>
        }
      </form>
    </mat-dialog-content>

    <mat-dialog-actions align="end">
      <button mat-button type="button" (click)="cancel()" [disabled]="saving()">Cancel</button>
      <button mat-flat-button color="primary" type="button" (click)="save()" [disabled]="saving()">
        {{ isEdit ? 'Save Changes' : 'Create User' }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .form-grid {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 4px 16px;
      padding-top: 8px;
      width: 100%;
      box-sizing: border-box;
    }
    .form-grid__full {
      grid-column: 1 / -1;
    }
    .toggles {
      display: flex;
      flex-direction: column;
      gap: 10px;
      padding: 12px 16px;
      margin-bottom: 8px;
      border-radius: 10px;
      background: var(--mat-sys-surface-container-high);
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
    @media (max-width: 640px) {
      .form-grid {
        grid-template-columns: 1fr;
        min-width: auto;
      }
    }
  `,
})
export class UserFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly users = inject(UsersService);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<UserFormDialog, boolean>);
  private readonly data = inject<UserFormDialogData>(MAT_DIALOG_DATA);

  readonly isEdit = this.data.user !== null;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly activeRoles = this.data.roles.filter((r) => r.isActive);

  readonly departments = toSignal(
    this.organization
      .searchDepartments({ page: 1, pageSize: 100, isActive: true, sortBy: 'code', sortDir: 'asc' })
      .pipe(map((r) => r.items)),
    { initialValue: [] as Department[] },
  );

  private readonly initialRoleIds: number[] = this.data.user
    ? this.data.roles
        .filter((r) => this.data.user!.roles.includes(r.code))
        .map((r) => r.id)
    : [];

  readonly form = this.fb.nonNullable.group({
    userName: [
      { value: this.data.user?.userName ?? '', disabled: this.isEdit },
      [Validators.required, Validators.maxLength(64), Validators.pattern(/^[A-Za-z0-9._-]+$/)],
    ],
    password: [
      '',
      this.isEdit ? [] : [Validators.required, Validators.minLength(6), Validators.maxLength(128)],
    ],
    fullName: [this.data.user?.fullName ?? '', [Validators.required, Validators.maxLength(128)]],
    email: [
      this.data.user?.email ?? '',
      [Validators.required, Validators.email, Validators.maxLength(256)],
    ],
    phoneNumber: [this.data.user?.phoneNumber ?? '', [Validators.maxLength(32)]],
    departmentId: [this.data.user?.departmentId ?? (null as number | null)],
    jobTitle: [this.data.user?.jobTitle ?? '', [Validators.maxLength(128)]],
    roleIds: [this.initialRoleIds, [Validators.required]],
    mustChangePassword: [this.data.user?.mustChangePassword ?? false],
    isActive: [this.data.user?.isActive ?? true],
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
      this.isEdit && this.data.user
        ? this.users.updateUser(this.data.user.id, {
            fullName: v.fullName.trim(),
            email: v.email.trim(),
            departmentId: v.departmentId,
            phoneNumber: v.phoneNumber.trim() || null,
            jobTitle: v.jobTitle.trim() || null,
            isActive: v.isActive,
            mustChangePassword: v.mustChangePassword,
            roleIds: v.roleIds,
            rowVersion: this.data.user.rowVersion,
          })
        : this.users.createUser({
            userName: v.userName.trim().toLowerCase(),
            password: v.password,
            fullName: v.fullName.trim(),
            email: v.email.trim(),
            departmentId: v.departmentId,
            phoneNumber: v.phoneNumber.trim() || null,
            jobTitle: v.jobTitle.trim() || null,
            roleIds: v.roleIds,
            mustChangePassword: v.mustChangePassword,
          });

    request$.subscribe({
      next: () => {
        this.notifications.success(this.isEdit ? 'User updated.' : 'User created.');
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
