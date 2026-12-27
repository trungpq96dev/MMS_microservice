import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { PermissionItem, RoleMaster } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { UsersService } from '../../../core/services/users.service';
import { MasterExcelToolbarComponent } from '../../../shared/components/master-excel-toolbar';
import { RoleFormDialog, RoleFormDialogData } from './role-form-dialog';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-role-list',
  imports: [
    MatPaginatorModule,
    AutoRowsDirective,
    RouterLink,
    MatCardModule,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatProgressBarModule,
    MatTooltipModule,
    MatDialogModule,
    MasterExcelToolbarComponent,
  ],
  templateUrl: './role-list.html',
  styleUrl: './role-list.scss',
})
export class RoleListPage {
  private readonly usersService = inject(UsersService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);

  readonly displayedColumns = ['code', 'name', 'description', 'userCount', 'policies', 'status', 'actions'];
  readonly loading = signal(true);
  readonly rows = signal<RoleMaster[]>([]);

  // ----------------------------------------------------------- phân trang --
  // Cắt tại chỗ: danh sách này nạp một lần, không có API phân trang riêng.
  readonly pageIndex = signal(0);
  readonly pageSize = signal(10);
  readonly pagedRows = computed(() => {
    const size = this.pageSize();
    const start = this.pageIndex() * size;
    return this.rows().slice(start, start + size);
  });
  readonly allPermissions = signal<PermissionItem[]>([]);

  readonly canCreate = computed(() => this.auth.hasPermission('Roles.Create'));
  readonly canUpdate = computed(() => this.auth.hasPermission('Roles.Update'));
  readonly canImport = computed(() => this.auth.hasPermission('Roles.Import'));

  constructor() {
    this.load();
  }

  menuCount(role: RoleMaster): number {
    return role.policies.filter((p) => p.startsWith('Menu.')).length;
  }

  actionCount(role: RoleMaster): number {
    return role.policies.filter((p) => !p.startsWith('Menu.')).length;
  }

  create(): void {
    this.openDialog(null);
  }

  edit(role: RoleMaster): void {
    this.openDialog(role);
  }

  private openDialog(role: RoleMaster | null): void {
    const data: RoleFormDialogData = {
      role,
      allPermissions: this.allPermissions(),
    };
    this.dialog
      .open(RoleFormDialog, {
        data,
        maxWidth: '96vw',
        autoFocus: 'first-tabbable',
      })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) {
          this.load();
        }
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
    forkJoin({
      roles: this.usersService.listRoles(),
      permissions: this.usersService.listPermissions(),
    }).subscribe({
      next: ({ roles, permissions }) => {
        this.rows.set(roles);
        this.allPermissions.set(permissions);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }
}
