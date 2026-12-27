import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { Supplier } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { LookupsService } from '../../../core/services/lookups.service';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { NotificationService } from '../../../core/services/notification.service';

@Component({
  selector: 'app-supplier-form-dialog',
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
    <h2 mat-dialog-title>{{ isEdit ? 'Edit Supplier' : 'Add Supplier' }}</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <form [formGroup]="form" class="form-grid" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>Supplier Code</mat-label>
          <input matInput formControlName="code" placeholder="SUP-001" />
          @if (form.controls.code.hasError('required')) {
            <mat-error>Supplier code is required.</mat-error>
          } @else if (form.controls.code.hasError('pattern')) {
            <mat-error>Letters, numbers, and . _ - only</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Supplier Name</mat-label>
          <input matInput formControlName="name" placeholder="Acme Co., Ltd." />
          @if (form.controls.name.hasError('required')) {
            <mat-error>Supplier name is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Contact Person</mat-label>
          <input matInput formControlName="contactName" />
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Phone</mat-label>
          <input matInput formControlName="phone" />
        </mat-form-field>

        <mat-form-field appearance="outline" class="form-grid__full">
          <mat-label>Email</mat-label>
          <input matInput type="email" formControlName="email" />
          @if (form.controls.email.hasError('email')) {
            <mat-error>Invalid email address.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline" class="form-grid__full">
          <mat-label>Address</mat-label>
          <textarea matInput rows="2" formControlName="address"></textarea>
        </mat-form-field>

        @if (isEdit) {
          <div class="form-grid__full">
            <mat-slide-toggle formControlName="isActive">Active</mat-slide-toggle>
          </div>
        }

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
        {{ isEdit ? 'Save Changes' : 'Create Supplier' }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .form-grid {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 4px 16px;
      padding-top: 8px;
      min-width: min(580px, 82vw);
    }
    .form-grid__full {
      grid-column: 1 / -1;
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
export class SupplierFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly catalog = inject(MasterCatalogService);
  private readonly lookups = inject(LookupsService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<SupplierFormDialog, boolean>);
  private readonly supplier = inject<Supplier | null>(MAT_DIALOG_DATA);

  readonly isEdit = this.supplier !== null;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    code: [
      { value: this.supplier?.code ?? '', disabled: this.isEdit },
      [Validators.required, Validators.maxLength(32), Validators.pattern(/^[A-Za-z0-9._-]+$/)],
    ],
    name: [this.supplier?.name ?? '', [Validators.required, Validators.maxLength(200)]],
    contactName: [this.supplier?.contactName ?? '', [Validators.maxLength(128)]],
    email: [this.supplier?.email ?? '', [Validators.email, Validators.maxLength(256)]],
    phone: [this.supplier?.phone ?? '', [Validators.maxLength(32)]],
    address: [this.supplier?.address ?? '', [Validators.maxLength(500)]],
    isActive: [this.supplier?.isActive ?? true],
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
      this.isEdit && this.supplier
        ? this.catalog.updateSupplier(this.supplier.id, {
            name: v.name.trim(),
            contactName: v.contactName.trim() || null,
            email: v.email.trim() || null,
            phone: v.phone.trim() || null,
            address: v.address.trim() || null,
            isActive: v.isActive,
            rowVersion: this.supplier.rowVersion,
          })
        : this.catalog.createSupplier({
            code: v.code.trim().toUpperCase(),
            name: v.name.trim(),
            contactName: v.contactName.trim() || null,
            email: v.email.trim() || null,
            phone: v.phone.trim() || null,
            address: v.address.trim() || null,
          });

    request$.subscribe({
      next: () => {
        this.lookups.refreshSuppliers();
        this.notifications.success(
          this.isEdit ? 'Supplier updated.' : 'Supplier created.',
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
