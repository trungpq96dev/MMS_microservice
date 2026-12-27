import { QrMigrated } from '../../../core/migration/migrated-features';
import { CurrencyPipe, DatePipe } from '@angular/common';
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
import { MatTooltipModule } from '@angular/material/tooltip';
import { toSignal } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../core/auth/auth.service';
import { RoleCodes } from '../../../core/models/auth.models';
import { LookupItem, MaterialListItem } from '../../../core/models/master-data.models';
import { PagedQuery } from '../../../core/models/paging.models';
import { toApiError } from '../../../core/services/api-error';
import { LookupsService } from '../../../core/services/lookups.service';
import { MaterialsService } from '../../../core/services/materials.service';
import { NotificationService } from '../../../core/services/notification.service';
import { MasterExcelToolbarComponent } from '../../../shared/components/master-excel-toolbar';
import { QrCode } from '../../../shared/components/qr-code/qr-code';
import { waitForPrintImages } from '../../../shared/print';
import { MaterialFormDialog, MaterialFormDialogData } from './material-form-dialog';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-material-list',
  imports: [
    FilterBarComponent,
    FormsModule,
    CurrencyPipe,
    DatePipe,
    MatCardModule,
    MatTableModule,
    MatSortModule,
    MatPaginatorModule,
    AutoRowsDirective,
    MatButtonModule,
    MatIconModule,
    MatMenuModule,
    MatTooltipModule,
    MatProgressBarModule,
    MatDialogModule,
    MasterExcelToolbarComponent,
    QrCode,
  ],
  templateUrl: './material-list.html',
  styleUrl: './material-list.scss',
})
export class MaterialListPage {
  private readonly materials = inject(MaterialsService);
  private readonly lookups = inject(LookupsService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);

  readonly displayedColumns = [
    'materialCode',
    'materialName',
    'categoryName',
    'supplierName',
    'uomCode',
    'defaultWarehouseCode',
    'expiryDate',
    'flags',
    'masterMaterialSize',
    'allowSizeRounding',
    'standardPrice',
    'status',
    'actions',
  ];

  readonly loading = signal(false);
  readonly rows = signal<MaterialListItem[]>([]);

  /**
   * Tem mã part đang chờ in.
   *
   * Trang in dựng từ chính signal này chứ không phải từ `rows()`, vì hai lệnh
   * in khác nhau: "in tem của một vật tư" chỉ cần một thẻ, còn "in cả trang"
   * lấy đúng những dòng đang hiển thị sau bộ lọc. Để rỗng ngoài lúc in nên
   * không tải mã QR của vật tư mà người dùng không yêu cầu.
   */
  readonly labelRows = signal<MaterialListItem[]>([]);

  protected printedAt = new Date();
  readonly totalCount = signal(0);
  // Lọc theo từng cột, thay cho ô tìm kiếm gộp cũ: ô gộp nhận một chuỗi rồi
  // OR qua nhiều cột nên mỗi lần gõ là quét toàn bảng; lọc theo cột chỉ chạm
  // đúng cột cần tìm. Nhóm vật tư và nhà cung cấp đã có select ở thanh lọc.
  readonly fMaterialCode = signal('');
  readonly fMaterialName = signal('');
  readonly categoryId = signal<number | null>(null);
  readonly supplierId = signal<number | null>(null);
  readonly roundingFilter = signal<boolean | null>(null);
  readonly activeFilter = signal<boolean | null>(null);

  readonly categories = toSignal(this.lookups.categories$, { initialValue: [] as LookupItem[] });
  readonly suppliers = toSignal(this.lookups.suppliers$, { initialValue: [] as LookupItem[] });

  /** Phân quyền động theo nút bấm (Admin có thể bật/tắt ở System -> Roles). */
  readonly canCreate = computed(() => this.auth.hasPermission('Materials.Create'));
  readonly canUpdate = computed(() => this.auth.hasPermission('Materials.Update'));
  readonly canImport = computed(() => this.auth.hasPermission('Materials.Import'));
  readonly qrMigrated = QrMigrated;
  readonly canExport = computed(() => this.auth.hasPermission('Materials.Export'));
  readonly canEdit = this.canUpdate;

  expiryState(expiryDate: string | null | undefined): 'none' | 'ok' | 'soon' | 'expired' {
    if (!expiryDate) return 'none';
    const today = new Date();
    const todayStr = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, '0')}-${String(today.getDate()).padStart(2, '0')}`;
    if (expiryDate < todayStr) return 'expired';
    const diffDays = Math.ceil((new Date(expiryDate).getTime() - new Date(todayStr).getTime()) / 86_400_000);
    return diffDays <= 30 ? 'soon' : 'ok';
  }

  private query: PagedQuery = { page: 1, pageSize: 20, sortBy: 'materialCode', sortDir: 'asc' };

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
    this.fMaterialCode.set('');
    this.fMaterialName.set('');
    this.categoryId.set(null);
    this.supplierId.set(null);
    this.roundingFilter.set(null);
    this.activeFilter.set(null);
    this.query = { ...this.query, page: 1, isActive: null };
    this.load();
  }

  reload(): void {
    this.load();
  }


  onSortChange(sort: Sort): void {
    this.query = {
      ...this.query,
      page: 1,
      sortBy: sort.direction ? sort.active : 'materialCode',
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

  edit(row: MaterialListItem): void {
    this.materials.getById(row.id).subscribe({
      next: (detail) => this.openDialog(detail),
      error: (error: unknown) => this.notifications.error(toApiError(error).message),
    });
  }

  toggleActive(row: MaterialListItem): void {
    this.materials.setActive(row.id, !row.isActive).subscribe({
      next: () => {
        this.notifications.success(
          row.isActive ? `Deactivated ${row.materialCode}.` : `Activated ${row.materialCode}.`,
        );
        this.load();
      },
      error: (error: unknown) => this.notifications.error(toApiError(error).message),
    });
  }

  private openDialog(material: Parameters<typeof this.dialogData>[0]): void {
    this.dialog
      .open(MaterialFormDialog, { data: this.dialogData(material), autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) {
          this.load();
        }
      });
  }

  private dialogData(material: MaterialFormDialogData['material']): MaterialFormDialogData {
    return { material };
  }

  load(): void {
    this.loading.set(true);

    this.materials
      .search(this.query, {
        categoryId: this.categoryId(),
        supplierId: this.supplierId(),
        allowSizeRounding: this.roundingFilter(),
        materialCode: this.fMaterialCode().trim() || null,
        materialName: this.fMaterialName().trim() || null,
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

  /** In tem QR cho một mã part. */
  printQr(row: MaterialListItem): void {
    this.printLabels([row]);
  }

  /** In tem QR cho mọi mã part đang hiển thị (đã qua bộ lọc và phân trang). */
  printAllQr(): void {
    const items = this.rows();

    if (items.length === 0) {
      this.notifications.error('Không có mã part nào để in.');
      return;
    }

    this.printLabels(items);
  }

  private printLabels(items: MaterialListItem[]): void {
    this.printedAt = new Date();
    this.labelRows.set(items);

    // Ảnh QR tải về qua HttpClient nên chưa có ngay khi Angular render thẻ.
    // Phải nói rõ cần bao nhiêu ảnh: không thì hàm chỉ thấy những ảnh đã xong
    // và in ra trang thiếu tem. Hạn chờ tính theo số tem vì mỗi tem là một
    // lượt gọi API, tối thiểu 1,5 giây và nhiều nhất 15 giây.
    const timeout = Math.min(15000, Math.max(1500, items.length * 400));

    void waitForPrintImages(timeout, items.length)
      .then(() => window.print())
      .finally(() => this.labelRows.set([]));
  }
}
