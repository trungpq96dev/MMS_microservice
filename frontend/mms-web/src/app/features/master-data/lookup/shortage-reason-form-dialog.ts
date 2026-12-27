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
import { ShortageReason, ShortageReasonScope } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { NotificationService } from '../../../core/services/notification.service';

@Component({
  selector: 'app-shortage-reason-form-dialog',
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
    <h2 mat-dialog-title>{{ isEdit ? 'Edit Lookup' : 'Add Lookup' }}</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <form [formGroup]="form" class="stack" (ngSubmit)="save()">
        @if (isEdit) {
          <mat-form-field appearance="outline">
            <mat-label>Code</mat-label>
            <input matInput [value]="reason!.code" disabled />
            <mat-hint>Code is auto-generated and cannot be edited.</mat-hint>
          </mat-form-field>
        }

        <mat-form-field appearance="outline">
          <mat-label>Category</mat-label>
          <mat-select formControlName="scope">
            <mat-option value="Picking">Reason Picking — issuing screen</mat-option>
            <mat-option value="Receiving">Reason Received — receiving screen</mat-option>
            <mat-option value="Both">Reason Both — used for both screens</mat-option>
          </mat-select>
          <mat-hint>Other screens filter lookup entries by this Category.</mat-hint>
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Value</mat-label>
          <input matInput formControlName="nameEn" placeholder="Pallet not found" />
          @if (form.controls.nameEn.hasError('required')) {
            <mat-error>Value is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Description</mat-label>
          <input matInput formControlName="nameVi" placeholder="Optional description / note" />
          @if (form.controls.nameVi.hasError('required')) {
            <mat-error>Description is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Sort Order</mat-label>
          <input matInput type="number" min="0" max="9999" formControlName="sortOrder" />
          <mat-hint>Lower numbers appear first in dropdowns. Leave blank to place at the end.</mat-hint>
        </mat-form-field>

        @if (isEdit) {
          <mat-slide-toggle formControlName="isActive">Active</mat-slide-toggle>
          <p class="note">
            Turning Active off hides this lookup from dropdowns while keeping it on historical documents.
          </p>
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
        {{ isEdit ? 'Save Changes' : 'Create Lookup' }}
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
    .note {
      margin: 0;
      font-size: 12px;
      opacity: 0.7;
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
export class ShortageReasonFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly catalog = inject(MasterCatalogService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<ShortageReasonFormDialog, boolean>);
  readonly reason = inject<ShortageReason | null>(MAT_DIALOG_DATA);

  readonly isEdit = this.reason !== null;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    nameEn: [this.reason?.nameEn ?? '', [Validators.required, Validators.maxLength(128)]],
    nameVi: [this.reason?.nameVi ?? '', [Validators.required, Validators.maxLength(128)]],
    scope: [(this.reason?.scope ?? 'Picking') as ShortageReasonScope, [Validators.required]],
    sortOrder: [
      this.reason?.sortOrder ?? (null as number | null),
      [Validators.min(0), Validators.max(9999)],
    ],
    isActive: [this.reason?.isActive ?? true],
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
      this.isEdit && this.reason
        ? this.catalog.updateShortageReason(this.reason.id, {
            nameEn: v.nameEn.trim(),
            nameVi: v.nameVi.trim(),
            scope: v.scope,
            sortOrder: Number(v.sortOrder ?? this.reason.sortOrder),
            isActive: v.isActive,
          })
        : this.catalog.createShortageReason({
            nameEn: v.nameEn.trim(),
            nameVi: v.nameVi.trim(),
            scope: v.scope,
            sortOrder: v.sortOrder === null ? null : Number(v.sortOrder),
          });

    request$.subscribe({
      next: () => {
        this.notifications.success(
          this.isEdit ? 'Lookup value updated.' : 'Lookup value created.',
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
