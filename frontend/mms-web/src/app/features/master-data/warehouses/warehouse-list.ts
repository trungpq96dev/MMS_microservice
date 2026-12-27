import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatExpansionModule } from '@angular/material/expansion';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { AuthService } from '../../../core/auth/auth.service';
import { Warehouse, WarehouseBin } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { MasterExcelToolbarComponent } from '../../../shared/components/master-excel-toolbar';
import { BinFormDialog } from './bin-form-dialog';
import { WarehouseFormDialog } from './warehouse-form-dialog';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

/** Nhãn và mô tả cho từng loại kho (spec 3.1). */
const WAREHOUSE_TYPE_INFO: Record<string, { label: string; hint: string; icon: string }> = {
  GPS: { label: 'GPS Warehouse', hint: 'Main warehouse for receiving and issuing materials to production', icon: 'warehouse' },
  Paint: { label: 'Paint Warehouse', hint: 'Paint warehouse; designated paint materials route directly here', icon: 'format_paint' },
  Special: { label: 'Special Warehouse', hint: 'Dedicated warehouse for controlled/special materials', icon: 'lock' },
  Other: { label: 'Other', hint: '', icon: 'inventory' },
};

@Component({
  selector: 'app-warehouse-list',
  imports: [
    MatPaginatorModule,
    AutoRowsDirective,
    MatCardModule,
    MatIconModule,
    MatButtonModule,
    MatExpansionModule,
    MatProgressBarModule,
    MatTooltipModule,
    MatDialogModule,
    MasterExcelToolbarComponent,
  ],
  templateUrl: './warehouse-list.html',
  styleUrl: './warehouse-list.scss',
})
export class WarehouseListPage {
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly auth = inject(AuthService);

  readonly loading = signal(true);
  readonly warehouses = signal<Warehouse[]>([]);

  // ----------------------------------------------------------- phân trang --
  // Lưới thẻ cũng phải cắt trang, nếu không trang lại dài ra và phải cuộn dọc.
  readonly pageIndex = signal(0);
  readonly pageSize = signal(4);
  readonly pagedWarehouses = computed(() => {
    const size = this.pageSize();
    const start = this.pageIndex() * size;
    return this.warehouses().slice(start, start + size);
  });

  onPageChange(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
  }

  /** Số thẻ do chiều cao khung quyết định, nên trang không phải cuộn dọc. */
  onAutoRows(rows: number): void {
    this.pageSize.set(rows);
    const lastIndex = Math.max(0, Math.ceil(this.warehouses().length / rows) - 1);
    if (this.pageIndex() > lastIndex) {
      this.pageIndex.set(lastIndex);
    }
  }
  readonly binsByWarehouse = signal<Record<number, WarehouseBin[]>>({});
  readonly loadingBins = signal<number | null>(null);
  /**
   * E36: nút theo QUYỀN, không theo tên role.
   *
   * Gắn cứng `hasRole(Admin)` làm mọi chỉnh sửa ở System -> Roles thành vô
   * nghĩa: cấp quyền cho một role khác thì nút vẫn ẩn, còn ẩn nút không phải
   * là phân quyền — backend mới là chỗ chặn thật.
   */
  readonly canEdit = computed(() => this.auth.hasPermission('Warehouses.Create'));

  constructor() {
    this.load();
  }

  typeInfo(type: string) {
    return WAREHOUSE_TYPE_INFO[type] ?? WAREHOUSE_TYPE_INFO['Other'];
  }

  openWarehouseDialog(warehouse: Warehouse | null): void {
    this.dialog
      .open(WarehouseFormDialog, { data: warehouse, autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) this.load();
      });
  }

  openBinDialog(warehouse: Warehouse): void {
    this.dialog
      .open(BinFormDialog, { data: warehouse, width: '560px', maxWidth: '94vw', autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) this.loadBins(warehouse, true);
      });
  }

  /** Nạp vị trí kho khi người dùng mở panel, tránh gọi thừa API. */
  loadBins(warehouse: Warehouse, force = false): void {
    if (!force && this.binsByWarehouse()[warehouse.id]) {
      return;
    }

    this.loadingBins.set(warehouse.id);

    this.organization.getBins(warehouse.id).subscribe({
      next: (bins) => {
        this.binsByWarehouse.update((current) => ({ ...current, [warehouse.id]: bins }));
        this.loadingBins.set(null);
      },
      error: (error: unknown) => {
        this.loadingBins.set(null);
        this.notifications.error(toApiError(error).message);
      },
    });
  }

  load(): void {
    this.loading.set(true);
    this.organization.searchWarehouses({ page: 1, pageSize: 100, sortBy: 'code', sortDir: 'asc' }).subscribe({
      next: (result) => {
        this.warehouses.set(result.items);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }
}
