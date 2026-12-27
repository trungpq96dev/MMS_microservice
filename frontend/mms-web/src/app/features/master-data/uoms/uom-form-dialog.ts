import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { UnitOfMeasureMaster } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { LookupsService } from '../../../core/services/lookups.service';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { NotificationService } from '../../../core/services/notification.service';

@Component({
  selector: 'app-uom-form-dialog',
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
    <h2 mat-dialog-title>{{ isEdit ? 'Edit Unit of Measure' : 'Add Unit of Measure' }}</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <form [formGroup]="form" class="stack" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>UOM Code</mat-label>
          <input matInput formControlName="code" placeholder="PCS, KG, L..." />
          @if (form.controls.code.hasError('required')) {
            <mat-error>UOM code is required.</mat-error>
          } @else if (form.controls.code.hasError('pattern')) {
            <mat-error>Letters, numbers, and . _ - only</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Unit Name</mat-label>
          <input matInput formControlName="name" placeholder="Piece, Kilogram, Liter..." />
          @if (form.controls.name.hasError('required')) {
            <mat-error>Unit name is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Decimal Places (0–4)</mat-label>
          <input matInput type="number" min="0" max="4" formControlName="decimalPlaces" />
          <mat-hint>0 = whole numbers only (PCS, BOX); 2–4 = decimals allowed (KG, L, M)</mat-hint>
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
        {{ isEdit ? 'Save Changes' : 'Create UOM' }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .stack {
      display: flex;
      flex-direction: column;
      gap: 8px;
      min-width: min(440px, 82vw);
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
export class UomFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly catalog = inject(MasterCatalogService);
  private readonly lookups = inject(LookupsService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<UomFormDialog, boolean>);
  private readonly uom = inject<UnitOfMeasureMaster | null>(MAT_DIALOG_DATA);

  readonly isEdit = this.uom !== null;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    code: [
      { value: this.uom?.code ?? '', disabled: this.isEdit },
      [Validators.required, Validators.maxLength(16), Validators.pattern(/^[A-Za-z0-9._-]+$/)],
    ],
    name: [this.uom?.name ?? '', [Validators.required, Validators.maxLength(64)]],
    decimalPlaces: [this.uom?.decimalPlaces ?? 0, [Validators.required, Validators.min(0), Validators.max(4)]],
    isActive: [this.uom?.isActive ?? true],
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
      this.isEdit && this.uom
        ? this.catalog.updateUnit(this.uom.id, {
            name: v.name.trim(),
            decimalPlaces: Number(v.decimalPlaces),
            isActive: v.isActive,
          })
        : this.catalog.createUnit({
            code: v.code.trim().toUpperCase(),
            name: v.name.trim(),
            decimalPlaces: Number(v.decimalPlaces),
          });

    request$.subscribe({
      next: () => {
        this.lookups.refreshUnits();
        this.notifications.success(
          this.isEdit ? 'Unit of measure updated.' : 'Unit of measure created.',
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
