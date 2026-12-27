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
import { Warehouse } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';

@Component({
  selector: 'app-warehouse-form-dialog',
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
    <h2 mat-dialog-title>{{ isEdit ? 'Edit Warehouse' : 'Add Warehouse' }}</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <form [formGroup]="form" class="stack" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>Warehouse Code</mat-label>
          <input matInput formControlName="code" placeholder="WH-GPS" />
          @if (form.controls.code.hasError('required')) {
            <mat-error>Warehouse code is required.</mat-error>
          } @else if (form.controls.code.hasError('pattern')) {
            <mat-error>Letters, numbers, and . _ - only</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Warehouse Name</mat-label>
          <input matInput formControlName="name" placeholder="GPS Warehouse..." />
          @if (form.controls.name.hasError('required')) {
            <mat-error>Warehouse name is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Warehouse Type</mat-label>
          <mat-select formControlName="warehouseType">
            <mat-option value="GPS">GPS Warehouse</mat-option>
            <mat-option value="Paint">Paint Warehouse</mat-option>
            <mat-option value="Special">Special Warehouse</mat-option>
            <mat-option value="Other">Other</mat-option>
          </mat-select>
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Description</mat-label>
          <textarea matInput rows="2" formControlName="description"></textarea>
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
        {{ isEdit ? 'Save Changes' : 'Create Warehouse' }}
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
export class WarehouseFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<WarehouseFormDialog, boolean>);
  private readonly warehouse = inject<Warehouse | null>(MAT_DIALOG_DATA);

  readonly isEdit = this.warehouse !== null;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    code: [
      { value: this.warehouse?.code ?? '', disabled: this.isEdit },
      [Validators.required, Validators.maxLength(32), Validators.pattern(/^[A-Za-z0-9._-]+$/)],
    ],
    name: [this.warehouse?.name ?? '', [Validators.required, Validators.maxLength(128)]],
    warehouseType: [
      (this.warehouse?.warehouseType ?? 'Other') as 'GPS' | 'Paint' | 'Special' | 'Other',
      [Validators.required],
    ],
    description: [this.warehouse?.description ?? '', [Validators.maxLength(256)]],
    isActive: [this.warehouse?.isActive ?? true],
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
      this.isEdit && this.warehouse
        ? this.organization.updateWarehouse(this.warehouse.id, {
            name: v.name.trim(),
            warehouseType: v.warehouseType,
            description: v.description.trim() || null,
            isActive: v.isActive,
            rowVersion: this.warehouse.rowVersion,
          })
        : this.organization.createWarehouse({
            code: v.code.trim().toUpperCase(),
            name: v.name.trim(),
            warehouseType: v.warehouseType,
            description: v.description.trim() || null,
          });

    request$.subscribe({
      next: () => {
        this.notifications.success(this.isEdit ? 'Warehouse updated.' : 'Warehouse created.');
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
