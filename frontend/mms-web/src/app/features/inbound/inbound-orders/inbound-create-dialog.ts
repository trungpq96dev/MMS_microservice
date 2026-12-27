import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { switchMap, tap } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { RouteRoles } from '../../../core/auth/role-permissions';
import { InboundRequestDetail } from '../../../core/models/inbound-request.models';
import { MaterialListItem, Supplier } from '../../../core/models/master-data.models';
import { PurchaseOrderListItem } from '../../../core/models/purchasing.models';
import { toApiError } from '../../../core/services/api-error';
import { InboundRequestsService } from '../../../core/services/inbound-requests.service';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { MaterialsService } from '../../../core/services/materials.service';
import { NotificationService } from '../../../core/services/notification.service';
import { PurchaseOrdersService } from '../../../core/services/purchasing.service';

export interface InboundCreateLine {
  materialId: number;
  searchText: string;
  requestedQuantity: number;
  unitCost: number;
  note: string;
}

@Component({
  selector: 'app-inbound-create-dialog',
  imports: [
    FormsModule,
    DatePipe,
    DecimalPipe,
    MatDialogModule,
    MatAutocompleteModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
    MatTooltipModule,
  ],
  templateUrl: './inbound-create-dialog.html',
  styleUrl: './inbound-create-dialog.scss',
})
export class InboundCreateDialog {
  private readonly service = inject(InboundRequestsService);

  /**
   * Id của phiếu nháp đã tạo được ở lần bấm trước, nếu có. Hộp thoại sống
   * cho tới khi đóng, nên nó đủ để lần bấm sau không tạo phiếu thứ hai (D30).
   */
  private readonly createdDraftId = signal<number | null>(null);
  private readonly materials = inject(MaterialsService);
  private readonly catalog = inject(MasterCatalogService);
  private readonly purchasing = inject(PurchaseOrdersService);
  private readonly auth = inject(AuthService);
  private readonly notifications = inject(NotificationService);
  private readonly dialogRef = inject(MatDialogRef<InboundCreateDialog, InboundRequestDetail | null>);

  readonly minExpectedDate = formatLocalDate(new Date());
  readonly saving = signal(false);
  readonly submitMode = signal<'draft' | 'submit' | null>(null);
  readonly loadingParts = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly suppliers = signal<Supplier[]>([]);
  readonly supplierParts = signal<MaterialListItem[]>([]);
  readonly openPos = signal<PurchaseOrderListItem[]>([]);

  readonly supplierId = signal<number | null>(null);
  readonly expectedDate = signal('');
  readonly selectedPoId = signal<number | null>(null);
  readonly notes = signal('');
  readonly lines = signal<InboundCreateLine[]>([createEmptyLine()]);

  readonly canPickPo = computed(() => this.auth.hasAnyRole(RouteRoles.PurchaseOrdersRead));

  readonly filteredPos = computed(() => {
    const supId = this.supplierId();
    if (!supId) return [];
    const sup = this.suppliers().find((s) => s.id === supId);
    if (!sup) return [];
    return this.openPos().filter(
      (p) =>
        p.status !== 'Cancelled' &&
        p.status !== 'Completed' &&
        (p.supplierName?.toLowerCase() === sup.name.toLowerCase()),
    );
  });

  readonly totals = computed(() => {
    let lineCount = 0;
    let totalQty = 0;
    let totalAmount = 0;
    for (const l of this.lines()) {
      if (l.materialId > 0 && l.requestedQuantity > 0) {
        lineCount++;
        totalQty += Number(l.requestedQuantity);
        totalAmount += Number(l.requestedQuantity) * Number(l.unitCost || 0);
      }
    }
    return { lineCount, totalQty, totalAmount };
  });

  constructor() {
    this.catalog.searchSuppliers({ page: 1, pageSize: 200, isActive: true, sortBy: 'name', sortDir: 'asc' }).subscribe({
      next: (res) => this.suppliers.set(res.items),
    });

    if (this.canPickPo()) {
      this.purchasing.search({ page: 1, pageSize: 100 }).subscribe({
        next: (res) => this.openPos.set(res.items),
        error: () => this.openPos.set([]),
      });
    }
  }

  onSupplierChange(newSupId: number | null): void {
    this.supplierId.set(newSupId);
    this.selectedPoId.set(null);
    this.errorMessage.set(null);
    this.lines.set([createEmptyLine()]);

    if (!newSupId) {
      this.supplierParts.set([]);
      return;
    }

    this.loadingParts.set(true);
    this.materials
      .search(
        { page: 1, pageSize: 200, isActive: true, sortBy: 'materialCode', sortDir: 'asc' },
        { supplierId: newSupId, onlyValid: true },
      )
      .subscribe({
        next: (res) => {
          this.supplierParts.set(res.items);
          this.loadingParts.set(false);
        },
        error: () => {
          this.supplierParts.set([]);
          this.loadingParts.set(false);
        },
      });
  }

  onPoChange(poId: number | null): void {
    this.selectedPoId.set(poId);
    if (!poId) return;

    this.purchasing.get(poId).subscribe({
      next: (po) => {
        if (po.expectedDate && po.expectedDate >= this.minExpectedDate && !this.expectedDate()) {
          this.expectedDate.set(po.expectedDate);
        }
        const validById = new Map(this.supplierParts().map((m) => [m.id, m]));
        const mapped: InboundCreateLine[] = [];
        for (const l of po.lines) {
          const mat = validById.get(l.materialId);
          const rem = Math.max(0, l.orderedQuantity - l.receivedQuantity);
          if (mat && rem > 0) {
            mapped.push({
              materialId: mat.id,
              searchText: `${mat.materialCode} — ${mat.materialName}`,
              requestedQuantity: rem,
              unitCost: l.unitPrice > 0 ? l.unitPrice : mat.standardPrice,
              note: '',
            });
          }
        }
        if (mapped.length > 0) {
          this.lines.set(mapped);
        }
      },
    });
  }

  materialById(id: number): MaterialListItem | undefined {
    return this.supplierParts().find((m) => m.id === id);
  }

  displayMaterial = (value: MaterialListItem | string | null): string => {
    if (!value) return '';
    if (typeof value === 'string') return value;
    return `${value.materialCode} — ${value.materialName}`;
  };

  filteredPartsForRow(index: number): MaterialListItem[] {
    const raw = this.lines()[index]?.searchText ?? '';
    const all = this.supplierParts();
    const trimmed = typeof raw === 'string' ? raw.trim() : '';
    if (!trimmed) return all.slice(0, 15);
    const term = normalizeText(trimmed);
    return all
      .filter(
        (m) =>
          normalizeText(m.materialCode).includes(term) ||
          normalizeText(m.materialName).includes(term) ||
          normalizeText(m.categoryName ?? '').includes(term),
      )
      .slice(0, 15);
  }

  isMaterialUsedElsewhere(rowIndex: number, materialId: number): boolean {
    return this.lines().some((l, idx) => idx !== rowIndex && l.materialId === materialId);
  }

  selectRowMaterial(index: number, mat: MaterialListItem): void {
    this.lines.update((list) =>
      list.map((l, idx) =>
        idx === index
          ? {
              ...l,
              materialId: mat.id,
              searchText: `${mat.materialCode} — ${mat.materialName}`,
              unitCost: mat.standardPrice,
            }
          : l,
      ),
    );
  }

  clearRowMaterial(index: number): void {
    this.lines.update((list) =>
      list.map((l, idx) =>
        idx === index ? { ...l, materialId: 0, searchText: '', unitCost: 0 } : l,
      ),
    );
  }

  updateLine(index: number, patch: Partial<InboundCreateLine>): void {
    this.lines.update((list) => list.map((l, idx) => (idx === index ? { ...l, ...patch } : l)));
  }

  addLine(): void {
    this.lines.update((list) => [...list, createEmptyLine()]);
  }

  removeLine(index: number): void {
    this.lines.update((list) => (list.length > 1 ? list.filter((_, i) => i !== index) : [createEmptyLine()]));
  }

  warehouseLocationLabel(mat: MaterialListItem): string {
    const wh = mat.destinationWarehouseCode || mat.defaultWarehouseCode || 'WH-GPS';
    return mat.defaultBinCode ? `${wh} · ${mat.defaultBinCode}` : wh;
  }

  materialSizeLabel(line: InboundCreateLine): string {
    const mat = this.materialById(line.materialId);
    if (!mat) return '—';
    return mat.packingRequired && mat.masterMaterialSize > 0 ? String(mat.masterMaterialSize) : '—';
  }

  save(submitAfterCreate: boolean): void {
    if (this.saving()) return;
    this.errorMessage.set(null);

    const supId = this.supplierId();
    if (!supId) {
      this.errorMessage.set('Please select a Supplier before choosing materials.');
      return;
    }

    const expDate = this.expectedDate().trim();
    if (!expDate) {
      const msg = 'Expected Delivery Date is required.';
      this.errorMessage.set(msg);
      this.notifications.error(msg);
      return;
    }
    if (expDate < this.minExpectedDate) {
      const msg = 'Expected delivery date cannot be earlier than today.';
      this.errorMessage.set(msg);
      this.notifications.error(msg);
      return;
    }

    const validLines = this.lines().filter((l) => l.materialId > 0 && Number(l.requestedQuantity) > 0);
    if (validLines.length === 0) {
      this.errorMessage.set('Please select at least 1 valid supplier material with quantity > 0.');
      return;
    }

    const seen = new Set<number>();
    for (const l of validLines) {
      if (seen.has(l.materialId)) {
        this.errorMessage.set('Each material can only appear on one line.');
        return;
      }
      seen.add(l.materialId);
    }

    const selectedPo = this.selectedPoId()
      ? this.filteredPos().find((p) => p.id === this.selectedPoId()) ?? null
      : null;

    this.saving.set(true);
    this.submitMode.set(submitAfterCreate ? 'submit' : 'draft');

    const payload = {
      supplierId: supId,
      purchaseOrderId: selectedPo?.id ?? null,
      referencePoNumber: selectedPo?.poNumber ?? null,
      expectedDate: expDate || null,
      notes: this.notes().trim() || null,
      lines: validLines.map((l) => ({
        materialId: l.materialId,
        requestedQuantity: Number(l.requestedQuantity),
        unitCost: Number(l.unitCost || 0),
        note: l.note.trim() || null,
      })),
    };

    /* D30: "Tạo và gửi" là hai lệnh. Tạo xong mà gửi lỗi — mất mạng, hết
       phiên, backend từ chối — thì phiếu nháp ĐÃ nằm trong database. Bấm lại
       mà vẫn gọi create là có hai phiếu giống hệt nhau, và người dùng không
       có cách nào biết. Nhớ lấy id của lần tạo đầu rồi lần sau chỉ cập nhật
       và gửi. */
    const draftId = this.createdDraftId();

    const saved$ = draftId
      ? this.service.update(draftId, payload)
      : this.service.create(payload).pipe(tap((created) => this.createdDraftId.set(created.id)));

    const req$ = submitAfterCreate
      ? saved$.pipe(switchMap((created) => this.service.submit(created.id)))
      : saved$;

    req$.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.submitMode.set(null);
        this.notifications.success(
          submitAfterCreate
            ? `Created and submitted inbound request ${saved.requestNumber} for approval.`
            : `Saved inbound request ${saved.requestNumber} (Requested).`,
        );
        this.dialogRef.close(saved);
      },
      error: (err: unknown) => {
        this.saving.set(false);
        this.submitMode.set(null);
        this.errorMessage.set(toApiError(err).message);
      },
    });
  }

  close(): void {
    this.dialogRef.close(null);
  }
}

function createEmptyLine(): InboundCreateLine {
  return { materialId: 0, searchText: '', requestedQuantity: 1, unitCost: 0, note: '' };
}

function formatLocalDate(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

function normalizeText(value: string): string {
  return value
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .toLowerCase();
}
