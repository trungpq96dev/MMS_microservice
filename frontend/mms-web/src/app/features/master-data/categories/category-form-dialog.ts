import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MaterialCategoryMaster } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { LookupsService } from '../../../core/services/lookups.service';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { NotificationService } from '../../../core/services/notification.service';

@Component({
  selector: 'app-category-form-dialog',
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
    <h2 mat-dialog-title>{{ isEdit ? 'Edit Material Category' : 'Add Material Category' }}</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <form [formGroup]="form" class="stack" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>Category Code</mat-label>
          <input matInput formControlName="code" placeholder="CAT-ELEC" />
          @if (form.controls.code.hasError('required')) {
            <mat-error>Category code is required.</mat-error>
          } @else if (form.controls.code.hasError('pattern')) {
            <mat-error>Letters, numbers, and . _ - only</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="outline">
          <mat-label>Category Name</mat-label>
          <input matInput formControlName="name" placeholder="Electrical Components..." />
          @if (form.controls.name.hasError('required')) {
            <mat-error>Category name is required.</mat-error>
          }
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
        {{ isEdit ? 'Save Changes' : 'Create Category' }}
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
export class CategoryFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly catalog = inject(MasterCatalogService);
  private readonly lookups = inject(LookupsService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<CategoryFormDialog, boolean>);
  private readonly category = inject<MaterialCategoryMaster | null>(MAT_DIALOG_DATA);

  readonly isEdit = this.category !== null;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    code: [
      { value: this.category?.code ?? '', disabled: this.isEdit },
      [Validators.required, Validators.maxLength(32), Validators.pattern(/^[A-Za-z0-9._-]+$/)],
    ],
    name: [this.category?.name ?? '', [Validators.required, Validators.maxLength(128)]],
    isActive: [this.category?.isActive ?? true],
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
      this.isEdit && this.category
        ? this.catalog.updateCategory(this.category.id, {
            name: v.name.trim(),
            isActive: v.isActive,
          })
        : this.catalog.createCategory({
            code: v.code.trim().toUpperCase(),
            name: v.name.trim(),
          });

    request$.subscribe({
      next: () => {
        this.lookups.refreshCategories();
        this.notifications.success(
          this.isEdit ? 'Material category updated.' : 'Material category created.',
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
