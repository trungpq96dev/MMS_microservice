import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { PagedQuery } from '../../../core/models/paging.models';
import {
  PurchaseOrderListItem,
  PurchaseOrderStatus,
  PurchaseOrderStatusInfo,
} from '../../../core/models/purchasing.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { PurchaseOrdersService } from '../../../core/services/purchasing.service';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-purchase-order-list',
  imports: [
    FilterBarComponent,
    FormsModule,
    RouterLink,
    DecimalPipe,
    DatePipe,
    MatCardModule,
    MatTableModule,
    MatPaginatorModule,
    AutoRowsDirective,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
  ],
  templateUrl: './purchase-order-list.html',
  styleUrl: './purchase-orders.scss',
})
export class PurchaseOrderListPage {
  private readonly orders = inject(PurchaseOrdersService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly displayedColumns = [
    'poNumber',
    'supplierName',
    'createdBy',
    'warehouseCode',
    'orderDate',
    'expectedDate',
    'status',
    'progress',
    'totalAmount',
  ];

  readonly loading = signal(false);
  readonly rows = signal<PurchaseOrderListItem[]>([]);
  readonly totalCount = signal(0);
  // Lọc theo từng cột, thay cho ô tìm kiếm gộp cũ: ô gộp nhận một chuỗi rồi
  // OR qua nhiều cột nên mỗi lần gõ là quét toàn bảng; lọc theo cột chỉ chạm
  // đúng cột cần tìm.
  readonly fPoNumber = signal('');
  readonly fSupplier = signal('');
  readonly fCreatedBy = signal('');
  readonly status = signal<PurchaseOrderStatus | null>(null);
  readonly onlyMine = signal(false);
  readonly highlightedId = signal<number | null>(null);

  readonly statusOptions = Object.keys(PurchaseOrderStatusInfo) as PurchaseOrderStatus[];

  readonly canWrite = computed(() =>
    // E36: hỏi đúng mã quyền endpoint đòi, không hỏi tên role.
    this.auth.hasPermission('PurchaseOrders.Create'),
  );

  private query: PagedQuery = { page: 1, pageSize: 20, sortBy: 'createdAt', sortDir: 'desc' };

  constructor() {
    const params = this.route.snapshot.queryParamMap;
    if (params.get('mine') === '1') {
      this.onlyMine.set(true);
    }
    const hl = Number(params.get('highlight'));
    if (Number.isFinite(hl) && hl > 0) {
      this.highlightedId.set(hl);
    }
    this.load();
  }

  get pageIndex(): number {
    return (this.query.page ?? 1) - 1;
  }

  get pageSize(): number {
    return this.query.pageSize ?? 20;
  }

  statusLabel(status: PurchaseOrderStatus): string {
    return PurchaseOrderStatusInfo[status]?.label ?? status;
  }

  statusTone(status: PurchaseOrderStatus): string {
    return PurchaseOrderStatusInfo[status]?.tone ?? 'neutral';
  }

  open(row: PurchaseOrderListItem): void {
    void this.router.navigate(['/purchase-orders', row.id]);
  }




  /** Chỉ gọi API khi bấm Search / Enter; mọi ô lọc chỉ ghi vào signal. */
  applyFilters(): void {
    this.query = { ...this.query, page: 1 };
    this.load();
  }

  resetFilters(): void {
    this.fPoNumber.set('');
    this.fSupplier.set('');
    this.fCreatedBy.set('');
    this.status.set(null);
    this.onlyMine.set(false);
    this.query = { ...this.query, page: 1 };
    this.load();
  }

  onPageChange(event: PageEvent): void {
    this.query = { ...this.query, page: event.pageIndex + 1, pageSize: event.pageSize };
    this.load();
  }

  /** Số dòng do chiều cao khung bảng quyết định, nên trang không phải cuộn dọc. */
  onAutoRows(rows: number): void {
    if (this.query.pageSize === rows) {
      return;
    }
    this.query = { ...this.query, page: 1, pageSize: rows };
    this.load();
  }

  load(): void {
    this.loading.set(true);

    this.orders
      .search({
        ...this.query,
        status: this.status(),
        createdByUserId: this.onlyMine() ? (this.auth.user()?.id ?? null) : null,
        poNumber: this.fPoNumber().trim() || null,
        supplier: this.fSupplier().trim() || null,
        createdBy: this.fCreatedBy().trim() || null,
      })
      .subscribe({
      next: (result) => {
        this.rows.set(result.items);
        this.totalCount.set(result.totalCount);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }
}
