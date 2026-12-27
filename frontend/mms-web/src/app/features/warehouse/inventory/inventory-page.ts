import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { InventoryDailyReconciliation, InventoryDailyReconRow } from '../../../core/models/inventory.models';
import { Warehouse } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { InventoryService } from '../../../core/services/inventory.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { FilterBarComponent } from '../../../shared/components/filter-bar';

type PeriodPreset = 'this-month' | 'last-month' | 'last-30' | 'custom';

function toIsoDate(d: Date): string {
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
}

function monthRange(year: number, monthIndex: number): { from: string; to: string } {
  const first = new Date(year, monthIndex, 1);
  const last = new Date(year, monthIndex + 1, 0);
  return { from: toIsoDate(first), to: toIsoDate(last) };
}

/**
 * Màn đối soát tồn kho (/inventory):
 * Part | Warehouse | Opening -> (In / Out) từng ngày -> Total In | Total Out | Closing.
 * Không có cột tiền; dễ khoanh vùng chính xác ngày phát sinh lệch tồn.
 */
@Component({
  selector: 'app-inventory-page',
  imports: [
    DecimalPipe,
    FilterBarComponent,
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatProgressBarModule,
    MatTooltipModule,
  ],
  templateUrl: './inventory-page.html',
  styleUrl: './inventory-page.scss',
})
export class InventoryPage {
  private readonly inventory = inject(InventoryService);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);

  private readonly todayIso = toIsoDate(new Date());

  protected readonly busy = signal(false);
  protected readonly exporting = signal(false);
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly data = signal<InventoryDailyReconciliation | null>(null);

  protected readonly periodPreset = signal<PeriodPreset>('this-month');
  protected readonly fromDate = signal<string>('');
  protected readonly toDate = signal<string>('');
  protected readonly warehouseId = signal<number | null>(null);
  protected readonly fMaterial = signal('');

  protected readonly dates = computed(() => this.data()?.dates ?? []);
  protected readonly rows = computed(() => this.data()?.rows ?? []);

  protected readonly diffCount = computed(
    () => this.rows().filter((r) => this.isMismatched(r)).length,
  );

  protected readonly totalOpening = computed(() =>
    this.rows().reduce((acc, r) => acc + r.openingStock, 0),
  );
  protected readonly totalInAll = computed(() =>
    this.rows().reduce((acc, r) => acc + r.totalIn, 0),
  );
  protected readonly totalOutAll = computed(() =>
    this.rows().reduce((acc, r) => acc + r.totalOut, 0),
  );
  protected readonly totalClosing = computed(() =>
    this.rows().reduce((acc, r) => acc + r.closingStock, 0),
  );

  constructor() {
    this.applyPresetRange('this-month');

    this.organization.searchWarehouses({ page: 1, pageSize: 100 }).subscribe({
      next: (res) => this.warehouses.set(res.items),
      error: () => this.warehouses.set([]),
    });

    this.load();
  }

  protected onPresetChange(preset: PeriodPreset): void {
    this.periodPreset.set(preset);
    if (preset !== 'custom') {
      this.applyPresetRange(preset);
      this.load();
    }
  }

  protected onDateInputChange(which: 'from' | 'to', value: string): void {
    if (which === 'from') {
      this.fromDate.set(value);
    } else {
      this.toDate.set(value);
    }
    this.periodPreset.set('custom');
  }

  protected applyFilters(): void {
    this.load();
  }

  protected resetFilters(): void {
    this.warehouseId.set(null);
    this.fMaterial.set('');
    this.periodPreset.set('this-month');
    this.applyPresetRange('this-month');
    this.load();
  }

  protected formatDay(isoDate: string): string {
    const [, m, d] = isoDate.split('-');
    return m && d ? `${d}/${m}` : isoDate;
  }

  protected isToday(isoDate: string): boolean {
    return isoDate === this.todayIso;
  }

  /** Chỉ kiểm tra lệch Closing vs CurrentStock khi kỳ xem bao gồm đến hôm nay. */
  protected isMismatched(row: InventoryDailyReconRow): boolean {
    return this.toDate() >= this.todayIso && Math.abs(row.closingStock - row.currentStock) > 0.0001;
  }

  protected load(): void {
    this.busy.set(true);
    const tzOffsetMinutes = -new Date().getTimezoneOffset();

    this.inventory
      .getDailyReconciliation({
        fromDate: this.fromDate() || null,
        toDate: this.toDate() || null,
        tzOffsetMinutes,
        warehouseId: this.warehouseId(),
        material: this.fMaterial().trim() || null,
      })
      .subscribe({
        next: (result) => {
          this.data.set(result);
          this.busy.set(false);
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.notifications.error(toApiError(error).message);
        },
      });
  }

  protected exportExcel(): void {
    if (this.exporting() || this.rows().length === 0) {
      return;
    }

    this.exporting.set(true);
    const tzOffsetMinutes = -new Date().getTimezoneOffset();
    const selectedWh = this.warehouses().find((w) => w.id === this.warehouseId());
    const warehouseLabel = selectedWh ? `${selectedWh.code} — ${selectedWh.name}` : null;

    this.inventory
      .exportDailyReconciliationExcel({
        fromDate: this.fromDate() || null,
        toDate: this.toDate() || null,
        tzOffsetMinutes,
        warehouseId: this.warehouseId(),
        material: this.fMaterial().trim() || null,
        warehouseLabel,
      })
      .subscribe({
        next: (blob) => {
          this.exporting.set(false);
          const url = URL.createObjectURL(blob);
          const a = document.createElement('a');
          a.href = url;
          a.download = `Inventory-Reconciliation-${this.data()?.fromDate ?? this.fromDate()}-${this.data()?.toDate ?? this.toDate()}.xlsx`;
          a.click();
          URL.revokeObjectURL(url);
        },
        error: (error: unknown) => {
          this.exporting.set(false);
          this.notifications.error(toApiError(error).message);
        },
      });
  }

  private applyPresetRange(preset: Exclude<PeriodPreset, 'custom'>): void {
    const now = new Date();
    if (preset === 'this-month') {
      const r = monthRange(now.getFullYear(), now.getMonth());
      this.fromDate.set(r.from);
      this.toDate.set(r.to);
    } else if (preset === 'last-month') {
      const r = monthRange(now.getFullYear(), now.getMonth() - 1);
      this.fromDate.set(r.from);
      this.toDate.set(r.to);
    } else {
      const start = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 29);
      this.fromDate.set(toIsoDate(start));
      this.toDate.set(toIsoDate(now));
    }
  }
}
