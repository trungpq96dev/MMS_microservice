import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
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
import { RoleLabels } from '../../../core/models/auth.models';
import { RoleMaster, UserAdmin } from '../../../core/models/master-data.models';
import { PagedQuery } from '../../../core/models/paging.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { UsersService } from '../../../core/services/users.service';
import { MasterExcelToolbarComponent } from '../../../shared/components/master-excel-toolbar';
import { ResetPasswordDialog } from './reset-password-dialog';
import { UserFormDialog, UserFormDialogData } from './user-form-dialog';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-user-list',
  imports: [
    FilterBarComponent,
    FormsModule,
    DatePipe,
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
  templateUrl: './user-list.html',
  styleUrl: './user-list.scss',
})
export class UserListPage {
  private readonly usersService = inject(UsersService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);

  readonly displayedColumns = [
    'userName',
    'fullName',
    'contact',
    'departmentName',
    'jobTitle',
    'roles',
    'lastLoginAt',
    'status',
    'actions',
  ];

  readonly loading = signal(false);
  readonly rows = signal<UserAdmin[]>([]);
  readonly roles = signal<RoleMaster[]>([]);
  readonly totalCount = signal(0);
  // Lọc theo từng cột, thay cho ô tìm kiếm gộp cũ: ô gộp nhận một chuỗi rồi
  // OR qua mọi cột nên mỗi lần gõ là quét toàn bảng; lọc theo cột chỉ chạm
  // đúng cột cần tìm. Cột Email & Phone hiển thị chung nên dùng chung một ô.
  readonly fUserName = signal('');
  readonly fFullName = signal('');
  readonly fContact = signal('');
  readonly fDepartment = signal('');
  readonly fJobTitle = signal('');
  readonly activeFilter = signal<boolean | null>(null);

  private query: PagedQuery = { page: 1, pageSize: 20, sortBy: 'userName', sortDir: 'asc' };

  constructor() {
    this.loadRoles();
    this.load();
  }

  get pageIndex(): number {
    return (this.query.page ?? 1) - 1;
  }

  get pageSize(): number {
    return this.query.pageSize ?? 20;
  }

  roleLabel(code: string): string {
    return RoleLabels[code] ?? code;
  }



  /** Chỉ gọi API khi bấm Search / Enter; mọi ô lọc chỉ ghi vào signal. */
  applyFilters(): void {
    this.query = { ...this.query, page: 1, isActive: this.activeFilter() };
    this.load();
  }

  resetFilters(): void {
    this.fUserName.set('');
    this.fFullName.set('');
    this.fContact.set('');
    this.fDepartment.set('');
    this.fJobTitle.set('');
    this.activeFilter.set(null);
    this.query = { ...this.query, page: 1, isActive: null };
    this.load();
  }

  onSortChange(sort: Sort): void {
    this.query = {
      ...this.query,
      page: 1,
      sortBy: sort.direction ? sort.active : 'userName',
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

  edit(row: UserAdmin): void {
    this.usersService.getUser(row.id).subscribe({
      next: (detail) => this.openDialog(detail),
      error: (err: unknown) => this.notifications.error(toApiError(err).message),
    });
  }

  resetPassword(row: UserAdmin): void {
    this.dialog.open(ResetPasswordDialog, { data: row, autoFocus: 'first-tabbable' });
  }

  toggleActive(row: UserAdmin): void {
    this.usersService.setUserActive(row.id, !row.isActive).subscribe({
      next: () => {
        this.notifications.success(
          row.isActive ? `Locked account ${row.userName}.` : `Activated account ${row.userName}.`,
        );
        this.load();
      },
      error: (err: unknown) => this.notifications.error(toApiError(err).message),
    });
  }

  private openDialog(user: UserAdmin | null): void {
    const data: UserFormDialogData = { user, roles: this.roles() };
    this.dialog
      .open(UserFormDialog, {
        data,
        width: '680px',
        maxWidth: '94vw',
        autoFocus: 'first-tabbable',
      })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) {
          this.load();
        }
      });
  }

  private loadRoles(): void {
    this.usersService.listRoles().subscribe({
      next: (list) => this.roles.set(list),
      error: () => {},
    });
  }

  load(): void {
    this.loading.set(true);
    this.usersService
      .searchUsers({
        ...this.query,
        userName: this.fUserName().trim() || null,
        fullName: this.fFullName().trim() || null,
        contact: this.fContact().trim() || null,
        department: this.fDepartment().trim() || null,
        jobTitle: this.fJobTitle().trim() || null,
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
