import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { BinPurpose, Warehouse } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';

@Component({
  selector: 'app-bin-form-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
  ],
  template: `
    <h2 mat-dialog-title>Add Bin Location · {{ warehouse.code }}</h2>

    @if (saving()) {
      <mat-progress-bar mode="indeterminate" />
    }

    <mat-dialog-content>
      <form [formGroup]="form" class="stack" (ngSubmit)="save()">
        <div class="row-2">
          <mat-form-field appearance="outline">
            <mat-label>Bin Code</mat-label>
            <input matInput formControlName="code" placeholder="A-01-01" />
            @if (form.controls.code.hasError('required')) {
              <mat-error>Bin code is required.</mat-error>
            } @else if (form.controls.code.hasError('pattern')) {
              <mat-error>Letters, numbers, and . _ - only</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>Bin Purpose</mat-label>
            <mat-select formControlName="binPurpose">
              <mat-option value="Storage">Storage (Main)</mat-option>
              <mat-option value="Receiving">Receiving Dock</mat-option>
              <mat-option value="Quarantine">QC Quarantine</mat-option>
              <mat-option value="NG_Scrap">NG / Scrap</mat-option>
              <mat-option value="Dispatch">Dispatch / Outbound</mat-option>
            </mat-select>
          </mat-form-field>
        </div>

        <div class="row-3">
          <mat-form-field appearance="outline">
            <mat-label>Zone</mat-label>
            <input matInput formControlName="zoneCode" placeholder="Z-MAIN" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Rack</mat-label>
            <input matInput formControlName="rackCode" placeholder="R01" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Shelf / Level</mat-label>
            <input matInput formControlName="shelfLevel" placeholder="L1" />
          </mat-form-field>
        </div>

        <mat-form-field appearance="outline">
          <mat-label>Location Name / Description</mat-label>
          <input matInput formControlName="name" placeholder="Rack A - Level 1 - Slot 1" />
        </mat-form-field>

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
        Add Bin
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .stack {
      display: flex;
      flex-direction: column;
      gap: 8px;
      width: 100%;
      box-sizing: border-box;
      padding-top: 8px;
    }
    .row-2 {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 12px;
    }
    .row-3 {
      display: grid;
      grid-template-columns: repeat(3, minmax(0, 1fr));
      gap: 12px;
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
export class BinFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<BinFormDialog, boolean>);
  readonly warehouse = inject<Warehouse>(MAT_DIALOG_DATA);

  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    code: [
      '',
      [Validators.required, Validators.maxLength(32), Validators.pattern(/^[A-Za-z0-9._-]+$/)],
    ],
    name: ['', [Validators.maxLength(128)]],
    zoneCode: ['Z-MAIN', [Validators.maxLength(32)]],
    rackCode: ['', [Validators.maxLength(32)]],
    shelfLevel: ['', [Validators.maxLength(16)]],
    binPurpose: ['Storage' as BinPurpose],
  });

  save(): void {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);

    const v = this.form.getRawValue();
    this.organization
      .createBin(this.warehouse.id, {
        code: v.code.trim().toUpperCase(),
        name: v.name.trim() || null,
        zoneCode: v.zoneCode.trim().toUpperCase() || null,
        rackCode: v.rackCode.trim().toUpperCase() || null,
        shelfLevel: v.shelfLevel.trim().toUpperCase() || null,
        binPurpose: v.binPurpose,
      })
      .subscribe({
        next: () => {
          this.notifications.success(`Bin location ${v.code.trim().toUpperCase()} added.`);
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
