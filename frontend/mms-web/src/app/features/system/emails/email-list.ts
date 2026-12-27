import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { forkJoin } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { RoleCodes } from '../../../core/models/auth.models';
import {
  EmailNotification,
  EmailStatus,
  EmailStatusCount,
  EmailStatusInfo,
} from '../../../core/models/email.models';
import { PagedQuery } from '../../../core/models/paging.models';
import { toApiError } from '../../../core/services/api-error';
import { EmailNotificationsService } from '../../../core/services/email-notifications.service';
import { NotificationService } from '../../../core/services/notification.service';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-email-list',
  imports: [
    FormsModule,
    DatePipe,
    MatCardModule,
    MatTableModule,
    MatPaginatorModule,
    AutoRowsDirective,
    MatFormFieldModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressBarModule,
  ],
  templateUrl: './email-list.html',
  styleUrl: './email-list.scss',
})
export class EmailListPage {
  private readonly emails = inject(EmailNotificationsService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly sanitizer = inject(DomSanitizer);

  readonly displayedColumns = [
    'createdAt',
    'event',
    'reference',
    'toAddresses',
    'status',
    'attempts',
    'actions',
  ];

  readonly loading = signal(false);
  readonly busyId = signal<number | null>(null);
  readonly rows = signal<EmailNotification[]>([]);
  readonly totalCount = signal(0);
  readonly summary = signal<EmailStatusCount[]>([]);
  readonly status = signal<EmailStatus | null>(null);

  readonly preview = signal<EmailNotification | null>(null);
  readonly previewBody = signal<SafeHtml | null>(null);

  readonly statusOptions = Object.keys(EmailStatusInfo) as EmailStatus[];

  readonly canRequeue = computed(() => this.auth.hasAnyRole([RoleCodes.Admin]));

  private query: PagedQuery = { page: 1, pageSize: 20, sortBy: 'createdAt', sortDir: 'desc' };

  constructor() {
    this.load();
  }

  get pageIndex(): number {
    return (this.query.page ?? 1) - 1;
  }

  get pageSize(): number {
    return this.query.pageSize ?? 20;
  }

  info(status: EmailStatus) {
    return EmailStatusInfo[status] ?? { label: status, tone: 'neutral' as const, hint: '' };
  }

  iconOf(status: EmailStatus): string {
    switch (status) {
      case 'Pending':
        return 'schedule';
      case 'Sent':
        return 'check_circle';
      case 'Failed':
        return 'error';
      case 'Dead':
        return 'delete_outline';
      default:
        return 'mail_outline';
    }
  }

  onStatusChange(status: EmailStatus | null): void {
    this.status.set(status);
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

  /**
   * Nội dung email do chính Backend dựng và đã HtmlEncode từng giá trị người
   * dùng nhập, nên hiển thị lại nguyên dạng ở đây là an toàn. Dùng
   * bypassSecurityTrust vì Angular mặc định bỏ hết style inline của email.
   */
  open(row: EmailNotification): void {
    if (this.preview()?.id === row.id) {
      this.preview.set(null);
      this.previewBody.set(null);
      return;
    }

    this.preview.set(row);
    this.previewBody.set(null);

    this.emails.getById(row.id).subscribe({
      next: (detail) =>
        this.previewBody.set(this.sanitizer.bypassSecurityTrustHtml(detail.bodyHtml)),
      error: (error: unknown) => this.notifications.error(toApiError(error).message),
    });
  }

  requeue(row: EmailNotification, event: Event): void {
    event.stopPropagation();
    this.busyId.set(row.id);

    this.emails.requeue(row.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.notifications.success(`Requeued email #${row.id}.`);
        this.load();
      },
      error: (error: unknown) => {
        this.busyId.set(null);
        this.notifications.error(toApiError(error).message);
      },
    });
  }

  countOf(status: EmailStatus): number {
    return this.summary().find((s) => s.status === status)?.count ?? 0;
  }

  private load(): void {
    this.loading.set(true);

    forkJoin({
      page: this.emails.search(this.query, { status: this.status() }),
      summary: this.emails.getSummary(),
    }).subscribe({
      next: ({ page, summary }) => {
        this.rows.set(page.items);
        this.totalCount.set(page.totalCount);
        this.summary.set(summary);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }
}
