import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import {
  MAT_DIALOG_DATA,
  MatDialogModule,
  MatDialogRef,
} from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { toSignal } from '@angular/core/rxjs-interop';
import { LookupItem, MaterialDetail, WarehouseBin } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { LookupsService } from '../../../core/services/lookups.service';
import { MaterialsService } from '../../../core/services/materials.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';

export interface MaterialFormDialogData {
  /** Null = tạo mới. */
  material: MaterialDetail | null;
}

@Component({
  selector: 'app-material-form-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatCheckboxModule,
    MatSlideToggleModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
  ],
  templateUrl: './material-form-dialog.html',
  styleUrl: './material-form-dialog.scss',
})
export class MaterialFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly materials = inject(MaterialsService);
  private readonly lookups = inject(LookupsService);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<MaterialFormDialog, boolean>);
  private readonly data = inject<MaterialFormDialogData>(MAT_DIALOG_DATA);

  readonly isEdit = this.data.material !== null;
  readonly saving = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly categories = toSignal(this.lookups.categories$, { initialValue: [] as LookupItem[] });
  readonly units = toSignal(this.lookups.unitsOfMeasure$, { initialValue: [] as LookupItem[] });
  readonly suppliers = toSignal(this.lookups.suppliers$, { initialValue: [] as LookupItem[] });
  readonly warehouses = toSignal(
    this.organization.searchWarehouses({ page: 1, pageSize: 100, isActive: true }),
    { initialValue: null },
  );
  readonly bins = signal<WarehouseBin[]>([]);

  readonly form = this.fb.nonNullable.group({
    materialCode: [
      { value: this.data.material?.materialCode ?? '', disabled: this.isEdit },
      [Validators.required, Validators.maxLength(32), Validators.pattern(/^[A-Za-z0-9._-]+$/)],
    ],
    materialName: [this.data.material?.materialName ?? '', [Validators.required, Validators.maxLength(200)]],
    description: [this.data.material?.description ?? ''],
    categoryId: [this.data.material?.categoryId ?? 0, [Validators.required, Validators.min(1)]],
    uomId: [this.data.material?.uomId ?? 0, [Validators.required, Validators.min(1)]],
    supplierId: [this.data.material?.supplierId ?? null as number | null],
    defaultWarehouseId: [this.data.material?.defaultWarehouseId ?? null as number | null],
    destinationWarehouseId: [this.data.material?.destinationWarehouseId ?? null as number | null],
    defaultBinId: [this.data.material?.defaultBinId ?? null as number | null],
    expiryDate: [this.data.material?.expiryDate ?? ''],
    materialRoutingType: [this.data.material?.materialRoutingType ?? ('Normal' as 'Normal' | 'Paint' | 'Special')],
    budgetRequired: [this.data.material?.budgetRequired ?? true],
    packingRequired: [this.data.material?.packingRequired ?? true],
    masterMaterialSize: [this.data.material?.masterMaterialSize ?? 1, [Validators.required, Validators.min(0.0001)]],
    allowSizeRounding: [this.data.material?.allowSizeRounding ?? false],
    fifoRequired: [this.data.material?.fifoRequired ?? true],
    standardPrice: [this.data.material?.standardPrice ?? 0, [Validators.required, Validators.min(0)]],
    minStockLevel: [this.data.material?.minStockLevel ?? null as number | null],
    isActive: [this.data.material?.isActive ?? true],
  });

  constructor() {
    const initialWh = this.data.material?.destinationWarehouseId ?? this.data.material?.defaultWarehouseId ?? null;
    if (initialWh) {
      this.loadBinsForWarehouse(initialWh, false);
    }
    this.form.controls.defaultWarehouseId.valueChanges.subscribe(() => this.onTargetWarehouseChanged());
    this.form.controls.destinationWarehouseId.valueChanges.subscribe(() => this.onTargetWarehouseChanged());
  }

  private onTargetWarehouseChanged(): void {
    const whId = this.form.controls.destinationWarehouseId.value ?? this.form.controls.defaultWarehouseId.value;
    this.loadBinsForWarehouse(whId, true);
  }

  private loadBinsForWarehouse(warehouseId: number | null, resetIfMismatch: boolean): void {
    if (!warehouseId) {
      this.bins.set([]);
      if (resetIfMismatch) this.form.controls.defaultBinId.setValue(null);
      return;
    }
    this.organization.getBins(warehouseId).subscribe({
      next: (list) => {
        this.bins.set(list.filter((b) => b.isActive));
        if (resetIfMismatch) {
          const curBin = this.form.controls.defaultBinId.value;
          if (curBin && !list.some((b) => b.id === curBin)) {
            this.form.controls.defaultBinId.setValue(null);
          }
        }
      },
      error: () => this.bins.set([]),
    });
  }

  /** spec 3.2: bắt buộc chia kiện thì MasterMaterialSize phải từ 1 trở lên. */
  get packingSizeInvalid(): boolean {
    const { packingRequired, masterMaterialSize } = this.form.getRawValue();
    return packingRequired && masterMaterialSize < 1;
  }

  save(): void {
    if (this.form.invalid || this.packingSizeInvalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);

    const value = this.form.getRawValue();
    const payload = {
      materialName: value.materialName.trim(),
      description: value.description?.trim() || null,
      categoryId: value.categoryId,
      uomId: value.uomId,
      supplierId: value.supplierId,
      defaultWarehouseId: value.defaultWarehouseId,
      destinationWarehouseId: value.destinationWarehouseId,
      defaultBinId: value.defaultBinId,
      expiryDate: value.expiryDate?.trim() || null,
      materialRoutingType: value.materialRoutingType,
      budgetRequired: value.budgetRequired,
      packingRequired: value.packingRequired,
      masterMaterialSize: value.masterMaterialSize,
      allowSizeRounding: value.allowSizeRounding,
      fifoRequired: value.fifoRequired,
      standardPrice: value.standardPrice,
      minStockLevel: value.minStockLevel,
    };

    const request$ =
      this.isEdit && this.data.material
        ? this.materials.update(this.data.material.id, {
            ...payload,
            isActive: value.isActive,
            // Gửi lại rowVersion đã nhận để Backend phát hiện sửa đồng thời (QĐ-03).
            rowVersion: this.data.material.rowVersion,
          })
        : this.materials.create({ ...payload, materialCode: value.materialCode.trim().toUpperCase() });

    request$.subscribe({
      next: () => {
        this.notifications.success(this.isEdit ? 'Material updated.' : 'Material created.');
        this.dialogRef.close(true);
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.errorMessage.set(toApiError(error).message);
      },
    });
  }

  cancel(): void {
    this.dialogRef.close(false);
  }
}
