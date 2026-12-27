import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { RouteRoles } from '../../../core/auth/role-permissions';
import { OutboundDailyMatrix } from '../../../core/models/inventory.models';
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

@Component({
  selector: 'app-outbound-stock-page',
  imports: [
    FilterBarComponent,
    DecimalPipe,
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatProgressBarModule,
  ],
  templateUrl: './outbound-stock-page.html',
  styleUrls: ['../../../shared/styles/stock-movement.scss', './outbound-stock-page.scss'],
})
export class OutboundStockPage {
  private readonly inventory = inject(InventoryService);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);

  private readonly todayIso = toIsoDate(new Date());

  protected readonly busy = signal(false);
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly matrix = signal<OutboundDailyMatrix | null>(null);

  protected readonly periodPreset = signal<PeriodPreset>('this-month');
  protected readonly fromDate = signal<string>('');
  protected readonly toDate = signal<string>('');
  protected readonly warehouseId = signal<number | null>(null);
  protected readonly transactionType = signal<string | null>(null);
  protected readonly fMaterial = signal('');

  protected readonly canOperateWarehouse = computed(() =>
    this.auth.hasAnyRole(RouteRoles.WarehouseOps),
  );

  protected readonly dates = computed(() => this.matrix()?.dates ?? []);
  protected readonly rows = computed(() => this.matrix()?.rows ?? []);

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
    this.transactionType.set(null);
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

  protected load(): void {
    this.busy.set(true);

    // Độ lệch phút so với UTC (GMT+7 = +420) để backend gom đúng ngày địa phương.
    const tzOffsetMinutes = -new Date().getTimezoneOffset();

    this.inventory
      .getOutboundDailyMatrix({
        fromDate: this.fromDate() || null,
        toDate: this.toDate() || null,
        tzOffsetMinutes,
        warehouseId: this.warehouseId(),
        transactionType: this.transactionType(),
        material: this.fMaterial().trim() || null,
      })
      .subscribe({
        next: (data) => {
          this.matrix.set(data);
          this.busy.set(false);
        },
        error: (error: unknown) => {
          this.busy.set(false);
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
