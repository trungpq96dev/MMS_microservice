import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTabsModule } from '@angular/material/tabs';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { Supplier, Warehouse } from '../../../core/models/master-data.models';
import {
  MonthlyPlanDetail,
  MonthlyPlanItemInput,
  MonthlyPlanListItem,
} from '../../../core/models/procurement.models';
import { toApiError } from '../../../core/services/api-error';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { PoMonthService } from '../../../core/services/procurement.service';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

interface EditablePlanRow extends MonthlyPlanItemInput {
  materialCode: string;
  materialName: string;
  uomCode: string;
  expectedQuantity: number;
}

@Component({
  selector: 'app-po-month-page',
  imports: [
    MatPaginatorModule,
    AutoRowsDirective,
    DatePipe,
    DecimalPipe,
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressBarModule,
    MatSelectModule,
    MatTabsModule,
  ],
  templateUrl: './po-month-page.html',
  styleUrl: '../../../shared/styles/stock-movement.scss',
})
export class PoMonthPage {
  private readonly poMonth = inject(PoMonthService);
  private readonly organization = inject(OrganizationService);
  private readonly catalog = inject(MasterCatalogService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  private readonly now = new Date();
  protected readonly filterYear = signal<number>(this.now.getFullYear());
  protected readonly filterMonth = signal<number | null>(null);
  protected readonly filterWarehouseId = signal<number | null>(null);

  protected readonly loading = signal(false);
  protected readonly working = signal(false);
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly suppliers = signal<Supplier[]>([]);
  protected readonly plans = signal<MonthlyPlanListItem[]>([]);
  protected readonly selected = signal<MonthlyPlanDetail | null>(null);

  // ----------------------------------------------------------- phân trang --
  // Danh sách kế hoạch nạp một lần nên cắt trang tại chỗ.
  protected readonly pageIndex = signal(0);
  protected readonly pageSize = signal(8);
  protected readonly pagedPlans = computed(() => {
    const size = this.pageSize();
    const start = this.pageIndex() * size;
    return this.plans().slice(start, start + size);
  });

  protected onPageChange(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
  }

  /** Số dòng do chiều cao khung bảng quyết định, nên trang không phải cuộn dọc. */
  protected onAutoRows(rows: number): void {
    this.pageSize.set(rows);
    this.pageIndex.set(
      Math.min(this.pageIndex(), Math.max(0, Math.ceil(this.plans().length / rows) - 1)),
    );
  }

  // Create / Suggest Plan mode
  protected readonly creating = signal(false);
  protected readonly newYear = signal<number>(this.now.getFullYear());
  protected readonly newMonth = signal<number>(this.now.getMonth() + 1);
  protected readonly newWarehouseId = signal<number>(0);
  protected readonly newNotes = signal('');
  protected readonly draftRows = signal<EditablePlanRow[]>([]);

  // Batch PO generation selection
  protected readonly selectedItemIds = signal<Set<number>>(new Set());
  protected readonly batchExpectedDate = signal('');

  protected readonly months = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
  protected readonly years = [this.now.getFullYear() - 1, this.now.getFullYear(), this.now.getFullYear() + 1];

  protected readonly canWrite = computed(() =>
    // E36: hỏi đúng mã quyền endpoint đòi, không hỏi tên role.
    this.auth.hasPermission('PoMonth.Create'),
  );

  protected readonly draftTotal = computed(() =>
    this.draftRows().reduce((s, r) => s + r.plannedQuantity * r.unitPrice, 0),
  );

  /** Group selected plan items by supplier so PM/GPS can review totals per supplier. */
  protected readonly groupedBySupplier = computed(() => {
    const plan = this.selected();
    if (!plan) {
      return [];
    }
    const map = new Map<
      string,
      { supplierName: string; supplierEmail: string | null; itemCount: number; plannedQty: number; orderedQty: number; receivedQty: number; plannedAmount: number }
    >();
    for (const item of plan.items) {
      const key = item.supplierName ?? 'Unassigned Supplier';
      const cur = map.get(key) ?? {
        supplierName: key,
        supplierEmail: item.supplierEmail,
        itemCount: 0,
        plannedQty: 0,
        orderedQty: 0,
        receivedQty: 0,
        plannedAmount: 0,
      };
      cur.itemCount++;
      cur.plannedQty += item.plannedQuantity;
      cur.orderedQty += item.orderedQuantity;
      cur.receivedQty += item.receivedQuantity;
      cur.plannedAmount += item.plannedAmount;
      map.set(key, cur);
    }
    return [...map.values()];
  });

  constructor() {
    this.organization.searchWarehouses({ page: 1, pageSize: 100 }).subscribe({
      next: (res) => {
        this.warehouses.set(res.items);
        if (res.items.length > 0 && !this.newWarehouseId()) {
          this.newWarehouseId.set(res.items[0].id);
        }
      },
    });
    this.catalog.searchSuppliers({ page: 1, pageSize: 200, isActive: true }).subscribe({
      next: (res) => this.suppliers.set(res.items),
    });
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.poMonth
      .search({
        year: this.filterYear(),
        month: this.filterMonth(),
        warehouseId: this.filterWarehouseId(),
      })
      .subscribe({
        next: (rows) => {
          this.plans.set(rows);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.loading.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected openCreate(): void {
    this.selected.set(null);
    this.creating.set(true);
    this.newNotes.set('');
    this.draftRows.set([]);
    this.loadSuggestions();
  }

  protected loadSuggestions(): void {
    const whId = this.newWarehouseId();
    if (!whId) {
      return;
    }
    this.working.set(true);
    this.poMonth.suggest(whId).subscribe({
      next: (items) => {
        this.working.set(false);
        const defaultSupplierId = this.suppliers()[0]?.id ?? null;
        this.draftRows.set(
          items.map((x) => ({
            materialId: x.materialId,
            materialCode: x.materialCode,
            materialName: x.materialName,
            uomCode: x.uomCode,
            supplierId: defaultSupplierId,
            currentStockSnapshot: x.currentStock,
            minStockLevel: x.minStockLevel,
            expectedQuantity: x.expectedQuantity,
            avgMonthlyUsage: x.avgMonthlyUsage,
            suggestedQuantity: x.suggestedQuantity,
            plannedQuantity: Math.ceil(x.suggestedQuantity),
            unitPrice: x.unitPrice,
            note: null,
          })),
        );
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  protected saveNewPlan(): void {
    const active = this.draftRows().filter((r) => r.plannedQuantity > 0);
    if (active.length === 0) {
      this.notifications.error('At least 1 material with a planned quantity > 0 is required.');
      return;
    }

    this.working.set(true);
    this.poMonth
      .create({
        planYear: this.newYear(),
        planMonth: this.newMonth(),
        warehouseId: this.newWarehouseId(),
        notes: this.newNotes().trim() || null,
        items: active.map((r) => ({
          materialId: r.materialId,
          supplierId: r.supplierId,
          currentStockSnapshot: r.currentStockSnapshot,
          minStockLevel: r.minStockLevel,
          avgMonthlyUsage: r.avgMonthlyUsage,
          suggestedQuantity: r.suggestedQuantity,
          plannedQuantity: Number(r.plannedQuantity),
          unitPrice: Number(r.unitPrice),
          note: r.note,
        })),
      })
      .subscribe({
        next: (created) => {
          this.working.set(false);
          this.creating.set(false);
          this.selected.set(created);
          this.notifications.success(`Monthly purchase plan ${created.planCode} created.`);
          this.load();
        },
        error: (err: unknown) => {
          this.working.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected selectPlan(plan: MonthlyPlanListItem): void {
    this.creating.set(false);
    this.working.set(true);
    this.selectedItemIds.set(new Set());
    this.poMonth.get(plan.id).subscribe({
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

  protected toggleItem(itemId: number, checked: boolean): void {
    this.selectedItemIds.update((set) => {
      const next = new Set(set);
      if (checked) {
        next.add(itemId);
      } else {
        next.delete(itemId);
      }
      return next;
    });
  }

  protected submitPlan(plan: MonthlyPlanDetail): void {
    this.runAction(this.poMonth.submit(plan.id), 'Monthly plan submitted for approval.');
  }

  protected approvePlan(plan: MonthlyPlanDetail): void {
    this.runAction(this.poMonth.approve(plan.id), 'Monthly plan approved — ready to generate POs by supplier.');
  }

  protected closePlan(plan: MonthlyPlanDetail): void {
    this.runAction(this.poMonth.close(plan.id), 'Monthly plan closed.');
  }

  protected generatePos(plan: MonthlyPlanDetail): void {
    const ids = [...this.selectedItemIds()];
    this.working.set(true);
    this.poMonth
      .createPurchaseOrders(plan.id, {
        planItemIds: ids.length > 0 ? ids : null,
        expectedDate: this.batchExpectedDate() || null,
        autoSubmit: false,
      })
      .subscribe({
        next: (pos) => {
          this.working.set(false);
          const codes = pos.map((p) => p.poNumber).join(', ');
          this.notifications.success(`Generated ${pos.length} Purchase Order(s) by supplier: ${codes}`);
          this.selectedItemIds.set(new Set());
          this.load();
          this.selectPlan({ id: plan.id } as MonthlyPlanListItem);
          if (pos.length > 0) {
            void this.router.navigate(['/purchase-orders'], {
              queryParams: { mine: '1', highlight: pos[0].id },
            });
          }
        },
        error: (err: unknown) => {
          this.working.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected generateInboundOrders(plan: MonthlyPlanDetail): void {
    const ids = [...this.selectedItemIds()];
    this.working.set(true);
    this.poMonth
      .generateInboundRequests(plan.id, {
        planItemIds: ids.length > 0 ? ids : null,
        expectedDate: this.batchExpectedDate() || null,
        autoSubmit: false,
      })
      .subscribe({
        next: (created) => {
          this.working.set(false);
          const numbers = created.map((r) => r.requestNumber).join(', ');
          this.notifications.success(
            `Created ${created.length} Inbound Order(s): ${numbers}.`,
          );
          this.selectedItemIds.set(new Set());
          this.load();
          this.selectPlan({ id: plan.id } as MonthlyPlanListItem);
        },
        error: (err: unknown) => {
          this.working.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected exportCsv(plan: MonthlyPlanDetail): void {
    const headers = [
      'PlanCode',
      'Supplier',
      'MaterialCode',
      'MaterialName',
      'Uom',
      'CurrentStock',
      'MinStock',
      'AvgMonthlyUsage',
      'SuggestedQty',
      'PlannedQty',
      'UnitPrice',
      'PlannedAmount',
      'OrderedQty',
      'ReceivedQty',
    ];
    const lines = plan.items.map((i) =>
      [
        plan.planCode,
        `"${(i.supplierName ?? '').replaceAll('"', '""')}"`,
        i.materialCode,
        `"${i.materialName.replaceAll('"', '""')}"`,
        i.uomCode,
        i.currentStockSnapshot,
        i.minStockLevel,
        i.avgMonthlyUsage,
        i.suggestedQuantity,
        i.plannedQuantity,
        i.unitPrice,
        i.plannedAmount,
        i.orderedQuantity,
        i.receivedQuantity,
      ].join(','),
    );
    const csv = '\uFEFF' + [headers.join(','), ...lines].join('\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `${plan.planCode}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }

  private runAction(obs: ReturnType<PoMonthService['submit']>, msg: string): void {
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
