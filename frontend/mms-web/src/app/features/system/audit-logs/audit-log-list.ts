import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { AuditActionLabels, AuditEntityLabels, AuditLog } from '../../../core/models/audit.models';
import { PagedQuery } from '../../../core/models/paging.models';
import { toApiError } from '../../../core/services/api-error';
import { AuditLogsService } from '../../../core/services/audit-logs.service';
import { NotificationService } from '../../../core/services/notification.service';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-audit-log-list',
  imports: [
    FilterBarComponent,
    FormsModule,
    DatePipe,
    MatCardModule,
    MatTableModule,
    MatPaginatorModule,
    AutoRowsDirective,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressBarModule,
  ],
  templateUrl: './audit-log-list.html',
  styleUrl: './audit-log-list.scss',
})
export class AuditLogListPage {
  private readonly auditLogs = inject(AuditLogsService);
  private readonly notifications = inject(NotificationService);

  readonly displayedColumns = ['createdAt', 'userName', 'action', 'entity', 'context', 'expand'];
  readonly loading = signal(false);
  readonly rows = signal<AuditLog[]>([]);
  readonly totalCount = signal(0);
  readonly expandedId = signal<number | null>(null);

  readonly entityType = signal<string | null>(null);
  readonly action = signal<string | null>(null);

  readonly entityOptions = Object.keys(AuditEntityLabels);
  readonly actionOptions = Object.keys(AuditActionLabels);

  private query: PagedQuery = { page: 1, pageSize: 25 };

  constructor() {
    this.load();
  }

  get pageIndex(): number {
    return (this.query.page ?? 1) - 1;
  }

  get pageSize(): number {
    return this.query.pageSize ?? 25;
  }

  actionLabel(action: string): string {
    return AuditActionLabels[action] ?? action;
  }

  entityLabel(entityType: string): string {
    return AuditEntityLabels[entityType] ?? entityType;
  }

  /** Lỗi đăng nhập hiển thị khác màu để dễ soát bảo mật. */
  isSecurityEvent(action: string): boolean {
    return action === 'LoginFailed';
  }

  toggleExpand(row: AuditLog): void {
    this.expandedId.update((current) => (current === row.id ? null : row.id));
  }

  prettyJson(value: string | null): string {
    if (!value) {
      return '—';
    }

    try {
      return JSON.stringify(JSON.parse(value), null, 2);
    } catch {
      return value;
    }
  }


  /** Chỉ gọi API khi bấm Search / Enter; mọi ô lọc chỉ ghi vào signal. */
  applyFilters(): void {
    this.query = { ...this.query, page: 1 };
    this.load();
  }

  resetFilters(): void {
    this.entityType.set(null);
    this.action.set(null);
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
    this.expandedId.set(null);

    this.auditLogs
      .search(this.query, { entityType: this.entityType(), action: this.action() })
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
