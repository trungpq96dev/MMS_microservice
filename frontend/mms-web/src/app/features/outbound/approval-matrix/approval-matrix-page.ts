import {
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { forkJoin } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { Department, UserAdmin } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import {
  IssueApprovalRule,
  IssueApprovalRuleFilter,
  IssueApprovalRulesService,
} from '../../../core/services/issue-approval-rules.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { UsersService } from '../../../core/services/users.service';
import { ApprovalRuleDialog, ApprovalRuleDialogData } from './approval-rule-dialog';

/** Nhớ mật độ dòng người dùng đã chọn, để lần sau vào vẫn như cũ. */
const DENSITY_KEY = 'mms.approvalMatrix.compact';

@Component({
  selector: 'app-approval-matrix-page',
  imports: [
    FormsModule,
    MatCardModule,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatTooltipModule,
    MatDialogModule,
  ],
  templateUrl: './approval-matrix-page.html',
  styleUrl: './approval-matrix-page.scss',
})
export class ApprovalMatrixPage {
  private readonly rulesService = inject(IssueApprovalRulesService);
  private readonly usersService = inject(UsersService);
  private readonly organization = inject(OrganizationService);
  private readonly dialog = inject(MatDialog);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  /**
   * Mỗi người một cột: tên, email và số điện thoại tách riêng. Gộp cả ba vào
   * một ô thì không ai lọc được "dòng nào thiếu email", cũng không copy được
   * riêng cột email ra ngoài. Cột đầu và cột Actions được ghim, phần giữa cuộn
   * ngang.
   */
  readonly displayedColumns = [
    'requester',
    'requesterEmail',
    'requesterPhone',
    'leader',
    'leaderEmail',
    'leaderPhone',
    'backup',
    'backupEmail',
    'backupPhone',
    'gps',
    'gpsEmail',
    'gpsPhone',
    'cc',
    'status',
    'actions',
  ];

  private readonly tableScroll = viewChild<ElementRef<HTMLElement>>('tableScroll');

  readonly loading = signal(true);
  readonly exporting = signal(false);
  readonly rows = signal<IssueApprovalRule[]>([]);
  readonly users = signal<UserAdmin[]>([]);
  readonly departments = signal<Department[]>([]);

  /** Dòng gọn (một hàng chữ) hay thoáng (xếp chồng như cũ). */
  readonly compact = signal(ApprovalMatrixPage.readDensity());

  // ------------------------------------------------------------- phân trang --
  readonly pageIndex = signal(0);
  /** Số dòng vừa đúng chiều cao còn lại — xem recomputePageSize(). */
  readonly pageSize = signal(10);

  readonly pagedRows = computed(() => {
    const size = this.pageSize();
    const start = this.pageIndex() * size;
    return this.rows().slice(start, start + size);
  });

  // --------------------------------------------------- ô lọc theo từng cột --
  readonly fRuleName = signal('');
  readonly fScope = signal<string | null>(null);
  readonly fDepartmentId = signal<number | null>(null);
  readonly fRequester = signal('');
  readonly fRequesterEmail = signal('');
  readonly fRequesterPhone = signal('');
  readonly fLeader = signal('');
  readonly fLeaderEmail = signal('');
  readonly fLeaderPhone = signal('');
  readonly fBackup = signal('');
  readonly fBackupEmail = signal('');
  readonly fBackupPhone = signal('');
  readonly fGps = signal('');
  readonly fGpsEmail = signal('');
  readonly fGpsPhone = signal('');
  readonly fCc = signal('');
  readonly fActive = signal<boolean | null>(null);

  readonly canCreate = computed(() => this.auth.hasPermission('ApprovalMatrix.Create'));
  readonly canUpdate = computed(() => this.auth.hasPermission('ApprovalMatrix.Update'));
  readonly canDelete = computed(() => this.auth.hasPermission('ApprovalMatrix.Delete'));

  readonly filterCount = computed(() => {
    const f = this.currentFilter();
    return Object.values(f).filter((v) => v !== null && v !== undefined && v !== '').length;
  });

  constructor() {
    this.loadReferenceData();
    this.load();

    // Lọc xong còn ít dòng hơn thì đừng đứng lại ở trang đã biến mất.
    effect(() => {
      const lastIndex = Math.max(0, Math.ceil(this.rows().length / this.pageSize()) - 1);
      if (this.pageIndex() > lastIndex) {
        this.pageIndex.set(lastIndex);
      }
    });

    afterNextRender(() => this.watchHeight());
  }

  scopeLabel(row: IssueApprovalRule): string {
    if (row.requesterUserId) return 'Specific User';
    if (row.requesterJobTitle) return 'Department + Job Title';
    return 'Department Default';
  }

  scopeTone(row: IssueApprovalRule): 'user' | 'title' | 'dept' {
    if (row.requesterUserId) return 'user';
    if (row.requesterJobTitle) return 'title';
    return 'dept';
  }

  /** Nhãn cột Requester: dòng đích danh thì là người, còn lại là phòng ban. */
  requesterLabel(row: IssueApprovalRule): string {
    return row.requesterUserId
      ? (row.requesterFullName ?? row.requesterUserName ?? '—')
      : (row.departmentName ?? 'All Departments');
  }

  onPageChange(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
  }

  /** Gọn gấp đôi số dòng trên cùng một chiều cao, không giấu dữ liệu nào. */
  toggleDensity(): void {
    const next = !this.compact();
    this.compact.set(next);
    try {
      localStorage.setItem(DENSITY_KEY, next ? '1' : '0');
    } catch {
      // chế độ riêng tư chặn localStorage — bỏ qua, chỉ mất việc ghi nhớ.
    }
    // Chiều cao dòng vừa đổi, đo lại sau khi trình duyệt vẽ xong.
    requestAnimationFrame(() => this.recomputePageSize());
  }

  /** Chỉ gọi API khi bấm Search hoặc Enter trong một ô lọc. */
  applyFilters(): void {
    this.pageIndex.set(0);
    this.load();
  }

  resetFilters(): void {
    this.fRuleName.set('');
    this.fScope.set(null);
    this.fDepartmentId.set(null);
    this.fRequester.set('');
    this.fRequesterEmail.set('');
    this.fRequesterPhone.set('');
    this.fLeader.set('');
    this.fLeaderEmail.set('');
    this.fLeaderPhone.set('');
    this.fBackup.set('');
    this.fBackupEmail.set('');
    this.fBackupPhone.set('');
    this.fGps.set('');
    this.fGpsEmail.set('');
    this.fGpsPhone.set('');
    this.fCc.set('');
    this.fActive.set(null);
    this.pageIndex.set(0);
    this.load();
  }

  create(): void {
    this.openDialog(null);
  }

  edit(row: IssueApprovalRule): void {
    this.openDialog(row);
  }

  remove(row: IssueApprovalRule): void {
    if (!confirm(`Delete approval rule "${row.ruleName}"?`)) {
      return;
    }

    this.rulesService.delete(row.id).subscribe({
      next: () => {
        this.notifications.success(`Deleted approval rule "${row.ruleName}".`);
        this.load();
      },
      error: (err: unknown) => this.notifications.error(toApiError(err).message),
    });
  }

  /** Xuất đúng những dòng đang lọc — Backend chạy lại cùng bộ lọc đó. */
  exportExcel(): void {
    if (this.exporting()) {
      return;
    }
    this.exporting.set(true);

    this.rulesService.export(this.currentFilter()).subscribe({
      next: (resp) => {
        this.exporting.set(false);
        const blob = resp.body;
        if (!blob) {
          return;
        }

        const fileName =
          this.fileNameFrom(resp.headers.get('content-disposition')) ??
          'issue_approval_matrix.xlsx';
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = fileName;
        link.click();
        URL.revokeObjectURL(url);
        this.notifications.success(`Exported ${fileName}.`);
      },
      error: (err: unknown) => {
        this.exporting.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  private fileNameFrom(header: string | null): string | null {
    if (!header) {
      return null;
    }
    const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(header);
    return match ? decodeURIComponent(match[1]) : null;
  }

  private static readDensity(): boolean {
    try {
      return localStorage.getItem(DENSITY_KEY) === '1';
    } catch {
      return false;
    }
  }

  /**
   * Trang không có thanh cuộn dọc, nên số dòng mỗi trang phải vừa đúng chỗ
   * trống. Khung bảng đổi kích thước (resize cửa sổ, thu gọn menu, đổi mật độ)
   * thì tính lại.
   */
  private watchHeight(): void {
    const host = this.tableScroll()?.nativeElement;
    if (!host || typeof ResizeObserver === 'undefined') {
      return;
    }

    const observer = new ResizeObserver(() => this.recomputePageSize());
    observer.observe(host);
    this.destroyRef.onDestroy(() => observer.disconnect());
    this.recomputePageSize();
  }

  private recomputePageSize(): void {
    const host = this.tableScroll()?.nativeElement;
    if (!host) {
      return;
    }

    const head = host.querySelector('thead');
    const row = host.querySelector('tbody tr.mat-mdc-row');
    const rowHeight = (row as HTMLElement | null)?.offsetHeight || (this.compact() ? 38 : 56);
    const available = host.clientHeight - ((head as HTMLElement | null)?.offsetHeight ?? 0);
    const next = Math.max(3, Math.floor(available / Math.max(rowHeight, 24)));

    if (next !== this.pageSize()) {
      this.pageSize.set(next);
    }
  }

  private currentFilter(): IssueApprovalRuleFilter {
    return {
      ruleName: this.fRuleName(),
      scope: this.fScope(),
      departmentId: this.fDepartmentId(),
      requester: this.fRequester(),
      requesterEmail: this.fRequesterEmail(),
      requesterPhone: this.fRequesterPhone(),
      leader: this.fLeader(),
      leaderEmail: this.fLeaderEmail(),
      leaderPhone: this.fLeaderPhone(),
      backup: this.fBackup(),
      backupEmail: this.fBackupEmail(),
      backupPhone: this.fBackupPhone(),
      gps: this.fGps(),
      gpsEmail: this.fGpsEmail(),
      gpsPhone: this.fGpsPhone(),
      cc: this.fCc(),
      isActive: this.fActive(),
    };
  }

  private openDialog(rule: IssueApprovalRule | null): void {
    const data: ApprovalRuleDialogData = {
      rule,
      users: this.users(),
      departments: this.departments(),
    };
    this.dialog
      .open(ApprovalRuleDialog, {
        data,
        maxWidth: '95vw',
        autoFocus: 'first-tabbable',
      })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) {
          this.load();
        }
      });
  }

  private loadReferenceData(): void {
    forkJoin({
      depts: this.organization.searchDepartments({ page: 1, pageSize: 100, sortBy: 'code', sortDir: 'asc' }),
      users: this.usersService.searchUsers({ page: 1, pageSize: 200, sortBy: 'userName', sortDir: 'asc' }),
    }).subscribe({
      next: ({ depts, users }) => {
        this.departments.set(depts.items);
        this.users.set(users.items);
      },
      error: () => {
        this.organization
          .searchDepartments({ page: 1, pageSize: 100, sortBy: 'code', sortDir: 'asc' })
          .subscribe({ next: (d) => this.departments.set(d.items) });
      },
    });
  }

  load(): void {
    this.loading.set(true);
    this.rulesService.search(this.currentFilter()).subscribe({
      next: (list) => {
        this.rows.set(list);
        this.loading.set(false);
        requestAnimationFrame(() => this.recomputePageSize());
      },
      error: (err: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }
}
