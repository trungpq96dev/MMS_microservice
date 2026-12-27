import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { AuthService } from '../../../core/auth/auth.service';
import { Department } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { MasterExcelToolbarComponent } from '../../../shared/components/master-excel-toolbar';
import { DepartmentFormDialog } from './department-form-dialog';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-department-list',
  imports: [
    MatPaginatorModule,
    AutoRowsDirective,
    MatCardModule,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressBarModule,
    MatDialogModule,
    MasterExcelToolbarComponent,
  ],
  templateUrl: './department-list.html',
  styleUrl: './department-list.scss',
})
export class DepartmentListPage {
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly auth = inject(AuthService);

  readonly displayedColumns = ['code', 'name', 'managerUserName', 'status', 'actions'];
  readonly loading = signal(true);
  readonly rows = signal<Department[]>([]);

  // ----------------------------------------------------------- phân trang --
  // Cắt tại chỗ: danh sách này nạp một lần, không có API phân trang riêng.
  readonly pageIndex = signal(0);
  readonly pageSize = signal(10);
  readonly pagedRows = computed(() => {
    const size = this.pageSize();
    const start = this.pageIndex() * size;
    return this.rows().slice(start, start + size);
  });
  /**
   * E36: nút theo QUYỀN, không theo tên role.
   *
   * Gắn cứng `hasRole(Admin)` làm mọi chỉnh sửa ở System -> Roles thành vô
   * nghĩa: cấp quyền cho một role khác thì nút vẫn ẩn, còn ẩn nút không phải
   * là phân quyền — backend mới là chỗ chặn thật.
   */
  readonly canEdit = computed(() => this.auth.hasPermission('Departments.Create'));

  constructor() {
    this.load();
  }

  openDialog(dept: Department | null): void {
    this.dialog
      .open(DepartmentFormDialog, { data: dept, autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) this.load();
      });
  }

  onPageChange(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
  }

  /** Số dòng do chiều cao khung bảng quyết định, nên trang không phải cuộn dọc. */
  onAutoRows(rows: number): void {
    this.pageSize.set(rows);
    const lastIndex = Math.max(0, Math.ceil(this.rows().length / rows) - 1);
    if (this.pageIndex() > lastIndex) {
      this.pageIndex.set(lastIndex);
    }
  }

  load(): void {
    this.loading.set(true);
    this.organization
      .searchDepartments({ page: 1, pageSize: 100, sortBy: 'code', sortDir: 'asc' })
      .subscribe({
        next: (result) => {
          this.rows.set(result.items);
          this.loading.set(false);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          this.notifications.error(toApiError(error).message);
        },
      });
  }
}
