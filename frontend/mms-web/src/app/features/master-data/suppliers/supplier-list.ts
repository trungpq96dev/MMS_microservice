import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSortModule, Sort } from '@angular/material/sort';
import { MatTableModule } from '@angular/material/table';
import { AuthService } from '../../../core/auth/auth.service';
import { Supplier } from '../../../core/models/master-data.models';
import { PagedQuery } from '../../../core/models/paging.models';
import { toApiError } from '../../../core/services/api-error';
import { LookupsService } from '../../../core/services/lookups.service';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { NotificationService } from '../../../core/services/notification.service';
import { MasterExcelToolbarComponent } from '../../../shared/components/master-excel-toolbar';
import { SupplierFormDialog } from './supplier-form-dialog';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-supplier-list',
  imports: [
    FilterBarComponent,
    FormsModule,
    MatCardModule,
    MatTableModule,
    MatSortModule,
    MatPaginatorModule,
    AutoRowsDirective,
    MatButtonModule,
    MatIconModule,
    MatMenuModule,
    MatProgressBarModule,
    MatDialogModule,
    MasterExcelToolbarComponent,
  ],
  templateUrl: './supplier-list.html',
  styleUrl: './supplier-list.scss',
})
export class SupplierListPage {
  private readonly catalog = inject(MasterCatalogService);
  private readonly lookups = inject(LookupsService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);

  readonly displayedColumns = [
    'code',
    'name',
    'contactName',
    'email',
    'phone',
    'status',
    'actions',
  ];

  readonly loading = signal(false);
  readonly rows = signal<Supplier[]>([]);
  readonly totalCount = signal(0);
  // Lọc theo từng cột, thay cho ô tìm kiếm gộp cũ: ô gộp nhận một chuỗi rồi
  // OR qua mọi cột nên mỗi lần gõ là quét toàn bảng; lọc theo cột chỉ chạm
  // đúng cột cần tìm.
  readonly fCode = signal('');
  readonly fName = signal('');
  readonly fContactName = signal('');
  readonly fEmail = signal('');
  readonly fPhone = signal('');
  readonly activeFilter = signal<boolean | null>(null);
  /**
   * E36: nút theo QUYỀN, không theo tên role.
   *
   * Gắn cứng `hasRole(Admin)` làm mọi chỉnh sửa ở System -> Roles thành vô
   * nghĩa: cấp quyền cho một role khác thì nút vẫn ẩn, còn ẩn nút không phải
   * là phân quyền — backend mới là chỗ chặn thật.
   */
  readonly canEdit = computed(() => this.auth.hasPermission('Suppliers.Create'));

  private query: PagedQuery = { page: 1, pageSize: 20, sortBy: 'code', sortDir: 'asc' };

  constructor() {
    this.load();
  }

  get pageIndex(): number {
    return (this.query.page ?? 1) - 1;
  }

  get pageSize(): number {
    return this.query.pageSize ?? 20;
  }



  /** Chỉ gọi API khi bấm Search / Enter; mọi ô lọc chỉ ghi vào signal. */
  applyFilters(): void {
    this.query = { ...this.query, page: 1, isActive: this.activeFilter() };
    this.load();
  }

  resetFilters(): void {
    this.fCode.set('');
    this.fName.set('');
    this.fContactName.set('');
    this.fEmail.set('');
    this.fPhone.set('');
    this.activeFilter.set(null);
    this.query = { ...this.query, page: 1, isActive: null };
    this.load();
  }

  onSortChange(sort: Sort): void {
    this.query = {
      ...this.query,
      page: 1,
      sortBy: sort.direction ? sort.active : 'code',
      sortDir: sort.direction || 'asc',
    };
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

  create(): void {
    this.openDialog(null);
  }

  edit(row: Supplier): void {
    this.catalog.getSupplier(row.id).subscribe({
      next: (detail) => this.openDialog(detail),
      error: (err: unknown) => this.notifications.error(toApiError(err).message),
    });
  }

  toggleActive(row: Supplier): void {
    this.catalog.setSupplierActive(row.id, !row.isActive).subscribe({
      next: () => {
        this.lookups.refreshSuppliers();
        this.notifications.success(
          row.isActive ? `Deactivated supplier ${row.code}.` : `Activated supplier ${row.code}.`,
        );
        this.load();
      },
      error: (err: unknown) => this.notifications.error(toApiError(err).message),
    });
  }

  private openDialog(supplier: Supplier | null): void {
    this.dialog
      .open(SupplierFormDialog, { data: supplier, autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) {
          this.load();
        }
      });
  }

  load(): void {
    this.loading.set(true);
    this.catalog
      .searchSuppliers({
        ...this.query,
        code: this.fCode().trim() || null,
        name: this.fName().trim() || null,
        contactName: this.fContactName().trim() || null,
        email: this.fEmail().trim() || null,
        phone: this.fPhone().trim() || null,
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
}
