import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { MaterialListItem, Supplier, Warehouse } from '../../../core/models/master-data.models';
import {
  PurchaseRequestDetail,
  PurchaseRequestListItem,
} from '../../../core/models/procurement.models';
import { toApiError } from '../../../core/services/api-error';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { MaterialsService } from '../../../core/services/materials.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { PurchaseRequestsService } from '../../../core/services/procurement.service';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

interface DraftPrLine {
  materialId: number;
  suggestedSupplierId: number | null;
  requestedQuantity: number;
  estimatedUnitPrice: number;
  note: string;
}

@Component({
  selector: 'app-purchase-request-page',
  imports: [
    AutoRowsDirective,
    DatePipe,
    DecimalPipe,
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatSelectModule,
  ],
  templateUrl: './purchase-request-page.html',
  styleUrl: '../../../shared/styles/stock-movement.scss',
})
export class PurchaseRequestPage {
  private readonly prs = inject(PurchaseRequestsService);
  private readonly organization = inject(OrganizationService);
  private readonly materials = inject(MaterialsService);
  private readonly catalog = inject(MasterCatalogService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly loading = signal(false);
  protected readonly working = signal(false);
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly materialOptions = signal<MaterialListItem[]>([]);
  protected readonly suppliers = signal<Supplier[]>([]);

  protected readonly rows = signal<PurchaseRequestListItem[]>([]);
  protected readonly totalCount = signal(0);
  protected readonly statusFilter = signal<string | null>(null);
  protected readonly warehouseFilter = signal<number | null>(null);
  protected readonly onlyMine = signal(false);
  // Lọc theo từng cột, thay cho ô tìm kiếm gộp cũ: ô gộp nhận một chuỗi rồi
  // OR qua nhiều cột nên mỗi lần gõ là quét toàn bảng; lọc theo cột chỉ chạm
  // đúng cột cần tìm.
  protected readonly fPrNumber = signal('');
  protected readonly fPurpose = signal('');
  protected readonly fRequester = signal('');
  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);

  protected readonly selected = signal<PurchaseRequestDetail | null>(null);
  protected readonly creating = signal(false);

  // Form state for Create/Edit PR
  protected readonly editingId = signal<number | null>(null);
  protected readonly formWarehouseId = signal<number>(0);
  protected readonly formRequiredDate = signal<string>('');
  protected readonly formPurpose = signal<string>('');
  protected readonly formNotes = signal<string>('');
  protected readonly formLines = signal<DraftPrLine[]>([]);

  // Convert-to-PO default supplier
  protected readonly convertSupplierId = signal<number | null>(null);

  // E36: hỏi đúng mã quyền endpoint đòi, không hỏi tên role.
  protected readonly canCreate = computed(() =>
    this.auth.hasPermission('PurchaseRequests.Create'),
  );

  protected readonly canApprove = computed(() =>
    this.auth.hasPermission('PurchaseRequests.Approve'),
  );

  protected readonly formTotal = computed(() =>
    this.formLines().reduce((s, l) => s + l.requestedQuantity * l.estimatedUnitPrice, 0),
  );

  constructor() {
    this.organization.searchWarehouses({ page: 1, pageSize: 100 }).subscribe({
      next: (res) => {
        this.warehouses.set(res.items);
        if (res.items.length > 0 && !this.formWarehouseId()) {
          this.formWarehouseId.set(res.items[0].id);
        }
      },
    });
    this.materials.search({ page: 1, pageSize: 200, isActive: true }, { onlyValid: true }).subscribe({
      next: (res) => this.materialOptions.set(res.items),
    });
    this.catalog.searchSuppliers({ page: 1, pageSize: 200, isActive: true }).subscribe({
      next: (res) => this.suppliers.set(res.items),
    });
    this.load();
  }

  /** Ô lọc cột chỉ ghi vào signal; chỉ gọi API khi bấm Lọc hoặc Enter. */
  protected applyFilters(): void {
    this.page.set(1);
    this.load();
  }

  protected resetFilters(): void {
    this.fPrNumber.set('');
    this.fPurpose.set('');
    this.fRequester.set('');
    this.statusFilter.set(null);
    this.warehouseFilter.set(null);
    this.page.set(1);
    this.load();
  }

  protected toggleMine(value: boolean): void {
    this.onlyMine.set(value);
    this.page.set(1);
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.prs
      .search({
        page: this.page(),
        pageSize: this.pageSize(),
        status: this.statusFilter(),
        warehouseId: this.warehouseFilter(),
        requesterUserId: this.onlyMine() ? (this.auth.user()?.id ?? null) : null,
        prNumber: this.fPrNumber().trim() || null,
        purpose: this.fPurpose().trim() || null,
        requester: this.fRequester().trim() || null,
      })
      .subscribe({
        next: (res) => {
          this.rows.set(res.items);
          this.totalCount.set(res.totalCount);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.loading.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected onPageChange(event: PageEvent): void {
    this.page.set(event.pageIndex + 1);
    this.pageSize.set(event.pageSize);
    this.load();
  }

  /** Số dòng do chiều cao khung bảng quyết định, nên trang không phải cuộn dọc. */
  protected onAutoRows(rows: number): void {
    if (this.pageSize() === rows) {
      return;
    }
    this.pageSize.set(rows);
    this.page.set(1);
    this.load();
  }

  protected openCreate(): void {
    this.selected.set(null);
    this.editingId.set(null);
    this.formPurpose.set('');
    this.formRequiredDate.set('');
    this.formNotes.set('');
    this.formLines.set([
      { materialId: 0, suggestedSupplierId: null, requestedQuantity: 1, estimatedUnitPrice: 0, note: '' },
    ]);
    this.creating.set(true);
  }

  protected loadLowStock(): void {
    const whId = this.formWarehouseId();
    if (!whId) {
      this.notifications.error('Please select a warehouse before loading below-minimum stock items.');
      return;
    }

    this.working.set(true);
    this.prs.getLowStockSuggestions(whId).subscribe({
      next: (items) => {
        this.working.set(false);
        if (items.length === 0) {
          this.notifications.success('No materials are currently below minimum stock level in this warehouse.');
          return;
        }
        this.formLines.set(
          items.map((x) => ({
            materialId: x.materialId,
            suggestedSupplierId: null,
            requestedQuantity: Math.max(1, Math.ceil(x.suggestedQuantity)),
            estimatedUnitPrice: x.standardPrice,
            note: `Stock ${x.currentStock} < Min ${x.minStockLevel}`,
          })),
        );
        if (!this.formPurpose()) {
          this.formPurpose.set('Replenish materials below minimum stock level');
        }
        this.notifications.success(`Loaded ${items.length} material(s) below minimum stock level.`);
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  protected addLine(): void {
    this.formLines.update((list) => [
      ...list,
      { materialId: 0, suggestedSupplierId: null, requestedQuantity: 1, estimatedUnitPrice: 0, note: '' },
    ]);
  }

  protected removeLine(idx: number): void {
    this.formLines.update((list) => (list.length > 1 ? list.filter((_, i) => i !== idx) : list));
  }

  protected onMaterialPick(line: DraftPrLine): void {
    const mat = this.materialOptions().find((m) => m.id === line.materialId);
    if (mat && !line.estimatedUnitPrice) {
      line.estimatedUnitPrice = mat.standardPrice;
    }
    this.formLines.update((list) => [...list]);
  }

  protected savePr(): void {
    const validLines = this.formLines().filter((l) => l.materialId > 0 && l.requestedQuantity > 0);
    if (!this.formWarehouseId() || !this.formPurpose().trim() || validLines.length === 0) {
      this.notifications.error('Please select a warehouse, enter a purpose, and add at least 1 valid material line.');
      return;
    }

    this.working.set(true);
    const payload = {
      warehouseId: this.formWarehouseId(),
      requiredDate: this.formRequiredDate() || null,
      purpose: this.formPurpose().trim(),
      notes: this.formNotes().trim() || null,
      lines: validLines.map((l) => ({
        materialId: l.materialId,
        suggestedSupplierId: l.suggestedSupplierId,
        requestedQuantity: Number(l.requestedQuantity),
        estimatedUnitPrice: Number(l.estimatedUnitPrice),
        note: l.note.trim() || null,
      })),
    };

    const editId = this.editingId();
    const req$ = editId ? this.prs.update(editId, payload) : this.prs.create(payload);

    req$.subscribe({
      next: (saved) => {
        this.working.set(false);
        this.creating.set(false);
        this.selected.set(saved);
        this.notifications.success(`Purchase request ${saved.prNumber} saved.`);
        this.load();
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  protected selectRow(row: PurchaseRequestListItem): void {
    this.creating.set(false);
    this.working.set(true);
    this.prs.get(row.id).subscribe({
      next: (detail) => {
        this.selected.set(detail);
        this.working.set(false);
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  protected submitPr(pr: PurchaseRequestDetail): void {
    this.runAction(this.prs.submit(pr.id), 'Purchase request submitted for approval.');
  }

  protected approvePr(pr: PurchaseRequestDetail): void {
    this.runAction(this.prs.approve(pr.id), 'Purchase request approved.');
  }

  protected rejectPr(pr: PurchaseRequestDetail): void {
    const reason = window.prompt('Enter rejection reason for this purchase request:');
    if (!reason?.trim()) {
      return;
    }
    this.runAction(this.prs.reject(pr.id, reason.trim()), 'Purchase request rejected.');
  }

  protected cancelPr(pr: PurchaseRequestDetail): void {
    this.runAction(this.prs.cancel(pr.id), 'Purchase request cancelled.');
  }

  protected convertToPo(pr: PurchaseRequestDetail): void {
    this.working.set(true);
    this.prs
      .convertToPo(pr.id, {
        defaultSupplierId: this.convertSupplierId(),
        expectedDate: pr.requiredDate,
        autoSubmit: false,
      })
      .subscribe({
        next: (pos) => {
          this.working.set(false);
          const numbers = pos.map((p) => p.poNumber).join(', ');
          this.notifications.success(`Converted to ${pos.length} Purchase Order(s): ${numbers}`);
          this.load();
          if (pos.length > 0) {
            void this.router.navigate(['/purchase-orders'], {
              queryParams: { mine: '1', highlight: pos[0].id },
            });
          } else {
            this.selectRow({ id: pr.id } as PurchaseRequestListItem);
          }
        },
        error: (err: unknown) => {
          this.working.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  private runAction(obs: ReturnType<PurchaseRequestsService['submit']>, msg: string): void {
    this.working.set(true);
    obs.subscribe({
      next: (updated) => {
        this.working.set(false);
        this.selected.set(updated);
        this.notifications.success(msg);
        this.load();
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }
}
