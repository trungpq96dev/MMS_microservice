import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatNativeDateModule } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { MaterialListItem, Supplier, WarehouseBin } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { MaterialsService } from '../../../core/services/materials.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { PurchaseOrdersService } from '../../../core/services/purchasing.service';

@Component({
  selector: 'app-purchase-order-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    DecimalPipe,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatDatepickerModule,
    MatNativeDateModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressBarModule,
  ],
  templateUrl: './purchase-order-form.html',
  styleUrl: './purchase-orders.scss',
})
export class PurchaseOrderFormPage {
  private readonly fb = inject(FormBuilder);
  private readonly orders = inject(PurchaseOrdersService);
  private readonly materials = inject(MaterialsService);
  private readonly organization = inject(OrganizationService);
  private readonly catalog = inject(MasterCatalogService);
  private readonly notifications = inject(NotificationService);
  private readonly router = inject(Router);

  /** Presence of an id indicates editing an existing draft (/purchase-orders/:id/edit). */
  readonly id = input<number | null, string | undefined>(null, {
    transform: (v) => (v ? Number(v) : null),
  });

  readonly isEdit = computed(() => this.id() !== null);
  readonly editingNumber = signal<string | null>(null);
  private rowVersion = '';

  readonly saving = signal(false);
  readonly loading = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly bins = signal<WarehouseBin[]>([]);

  readonly suppliers = toSignal(
    this.catalog.searchSuppliers({ page: 1, pageSize: 200, isActive: true, sortBy: 'name', sortDir: 'asc' }),
    { initialValue: null },
  );

  readonly warehouses = toSignal(
    this.organization.searchWarehouses({ page: 1, pageSize: 100, isActive: true }),
    { initialValue: null },
  );

  readonly materialOptions = toSignal(
    this.materials.search(
      {
        page: 1,
        pageSize: 200,
        isActive: true,
        sortBy: 'materialCode',
        sortDir: 'asc',
      },
      { onlyValid: true },
    ),
    { initialValue: null },
  );

  readonly form = this.fb.nonNullable.group({
    supplierId: [null as number | null],
    supplierName: ['', [Validators.required, Validators.maxLength(200)]],
    supplierCode: ['', [Validators.maxLength(32)]],
    supplierEmail: ['', [Validators.email, Validators.maxLength(200)]],
    warehouseId: [0, [Validators.required, Validators.min(1)]],
    binId: [null as number | null],
    orderDate: [new Date(), [Validators.required]],
    expectedDate: [null as Date | null],
    notes: ['', [Validators.maxLength(1000)]],
    lines: this.fb.array([this.createLine()]),
  });

  readonly total = signal(0);

  constructor() {
    queueMicrotask(() => {
      const editId = this.id();
      if (editId) {
        this.loadForEdit(editId);
      }
    });
  }

  get lines(): FormArray {
    return this.form.controls.lines;
  }

  materialById(id: number): MaterialListItem | undefined {
    return this.materialOptions()?.items.find((m) => m.id === id);
  }

  onSupplierChange(supplierId: number | null): void {
    if (!supplierId) {
      return;
    }
    const found: Supplier | undefined = this.suppliers()?.items.find((s) => s.id === supplierId);
    if (!found) {
      return;
    }
    this.form.patchValue({
      supplierName: found.name,
      supplierCode: found.code,
      supplierEmail: found.email ?? '',
    });
  }

  packageCount(index: number): number {
    const line = this.lines.at(index);
    const material = this.materialById(line.value.materialId ?? 0);
    const quantity = Number(line.value.orderedQuantity ?? 0);

    if (!material?.packingRequired || material.masterMaterialSize <= 0 || quantity <= 0) {
      return 0;
    }

    return Math.ceil(quantity / material.masterMaterialSize);
  }

  lineAmount(index: number): number {
    const line = this.lines.at(index);
    const quantity = Number(line.value.orderedQuantity ?? 0);
    const price = Number(line.value.unitPrice ?? 0);

    return quantity > 0 && price > 0 ? quantity * price : 0;
  }

  onWarehouseChange(warehouseId: number): void {
    this.form.controls.binId.setValue(null);
    this.bins.set([]);

    if (!warehouseId) {
      return;
    }

    this.organization.getBins(warehouseId).subscribe({
      next: (bins) => this.bins.set(bins),
      error: () => this.bins.set([]),
    });
  }

  addLine(): void {
    this.lines.push(this.createLine());
    this.recalculate();
  }

  removeLine(index: number): void {
    if (this.lines.length === 1) {
      return;
    }
    this.lines.removeAt(index);
    this.recalculate();
  }

  onMaterialChange(index: number, materialId: number): void {
    const material = this.materialById(materialId);
    const control = this.lines.at(index);

    if (material && !control.value.unitPrice) {
      control.patchValue({ unitPrice: material.standardPrice });
    }

    this.recalculate();
  }

  recalculate(): void {
    let total = 0;

    for (let i = 0; i < this.lines.length; i++) {
      total += this.lineAmount(i);
    }

    this.total.set(total);
  }

  save(): void {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();

    const duplicate = value.lines
      .map((l) => l.materialId)
      .find((id, index, all) => all.indexOf(id) !== index);

    if (duplicate) {
      this.errorMessage.set('Each material can only appear on one line in the order.');
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);

    const payload = {
      supplierId: value.supplierId,
      supplierName: value.supplierName.trim(),
      supplierCode: value.supplierCode?.trim() || null,
      supplierEmail: value.supplierEmail?.trim() || null,
      warehouseId: value.warehouseId,
      binId: value.binId,
      orderDate: toIsoDate(value.orderDate)!,
      expectedDate: toIsoDate(value.expectedDate),
      notes: value.notes?.trim() || null,
      lines: value.lines.map((line) => ({
        materialId: line.materialId!,
        orderedQuantity: Number(line.orderedQuantity),
        unitPrice: Number(line.unitPrice),
        note: null,
      })),
    };

    const editId = this.id();
    const request$ = editId
      ? this.orders.update(editId, payload, this.rowVersion)
      : this.orders.create(payload);

    request$.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.notifications.success(
          editId ? `Purchase order ${saved.poNumber} updated.` : `Purchase order ${saved.poNumber} created.`,
        );
        if (editId) {
          void this.router.navigate(['/purchase-orders', saved.id]);
        } else {
          void this.router.navigate(['/purchase-orders'], {
            queryParams: { mine: '1', highlight: saved.id },
          });
        }
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.errorMessage.set(toApiError(error).message);
      },
    });
  }

  private loadForEdit(id: number): void {
    this.loading.set(true);
    this.orders.get(id).subscribe({
      next: (po) => {
        this.loading.set(false);
        this.editingNumber.set(po.poNumber);
        this.rowVersion = po.rowVersion;

        this.organization.getBins(po.warehouseId).subscribe({
          next: (bins) => this.bins.set(bins),
          error: () => this.bins.set([]),
        });

        this.form.patchValue({
          supplierId: po.supplierId,
          supplierName: po.supplierName,
          supplierCode: po.supplierCode ?? '',
          supplierEmail: po.supplierEmail ?? '',
          warehouseId: po.warehouseId,
          binId: po.binId,
          orderDate: new Date(`${po.orderDate}T00:00:00`),
          expectedDate: po.expectedDate ? new Date(`${po.expectedDate}T00:00:00`) : null,
          notes: po.notes ?? '',
        });

        this.lines.clear();
        for (const line of po.lines) {
          this.lines.push(
            this.fb.nonNullable.group({
              materialId: [line.materialId, [Validators.required, Validators.min(1)]],
              orderedQuantity: [line.orderedQuantity, [Validators.required, Validators.min(0.0001)]],
              unitPrice: [line.unitPrice, [Validators.required, Validators.min(0)]],
            }),
          );
        }
        if (this.lines.length === 0) {
          this.lines.push(this.createLine());
        }
        this.recalculate();
      },
      error: (err: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(err).message);
        void this.router.navigate(['/purchase-orders']);
      },
    });
  }

  private createLine() {
    return this.fb.nonNullable.group({
      materialId: [0, [Validators.required, Validators.min(1)]],
      orderedQuantity: [1, [Validators.required, Validators.min(0.0001)]],
      unitPrice: [0, [Validators.required, Validators.min(0)]],
    });
  }
}

function toIsoDate(value: Date | null): string | null {
  if (!value) {
    return null;
  }

  const year = value.getFullYear();
  const month = `${value.getMonth() + 1}`.padStart(2, '0');
  const day = `${value.getDate()}`.padStart(2, '0');

  return `${year}-${month}-${day}`;
}
