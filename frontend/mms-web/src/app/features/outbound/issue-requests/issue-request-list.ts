import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { RoleCodes } from '../../../core/models/auth.models';
import {
  ApprovalStatus,
  ApprovalStatusInfo,
  IssueRequestDetail,
  IssueRequestLine,
  IssueRequestListItem,
} from '../../../core/models/issue-request.models';
import { Department } from '../../../core/models/master-data.models';
import { PagedQuery } from '../../../core/models/paging.models';
import { toApiError } from '../../../core/services/api-error';
import { InventoryService } from '../../../core/services/inventory.service';
import { IssueRequestsService } from '../../../core/services/issue-requests.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import { QrCode } from '../../../shared/components/qr-code/qr-code';
import { ReasonDialog, ReasonDialogData } from '../../../shared/components/reason-dialog/reason-dialog';
import { waitForPrintImages } from '../../../shared/print';
import { IssueRequestFormPage } from './issue-request-form';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

export interface TimelineEntry {
  title: string;
  at: string;
  by: string;
  tone: 'green' | 'blue' | 'red' | 'ring';
  comment?: string | null;
}

@Component({
  selector: 'app-issue-request-list',
  imports: [
    AutoRowsDirective,
    FilterBarComponent,
    QrCode,
    FormsModule,
    RouterLink,
    DecimalPipe,
    DatePipe,
    MatButtonModule,
    MatIconModule,
    MatMenuModule,
    MatProgressBarModule,
    MatTooltipModule,
  ],
  templateUrl: './issue-request-list.html',
  styleUrl: './issue-request-list.scss',
})
export class IssueRequestListPage {
  private readonly requests = inject(IssueRequestsService);
  private readonly organization = inject(OrganizationService);
  private readonly inventory = inject(InventoryService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly loading = signal(false);
  readonly loadingDetail = signal(false);
  readonly working = signal(false);
  readonly rows = signal<IssueRequestListItem[]>([]);
  readonly departments = signal<Department[]>([]);
  readonly totalCount = signal(0);

  // Lọc theo từng cột, thay cho ô tìm kiếm gộp cũ: ô gộp nhận một chuỗi rồi
  // OR qua mọi cột (kể cả sang bảng chi tiết vật tư) nên mỗi lần gõ là quét
  // toàn bộ; lọc theo cột chỉ chạm đúng cột cần tìm.
  readonly fRequestNumber = signal('');
  readonly fRequester = signal('');
  readonly fMaterial = signal('');
  readonly approvalStatus = signal<ApprovalStatus | null>(null);
  readonly departmentId = signal<number | null>(null);
  readonly fromDate = signal('');
  readonly toDate = signal('');
  readonly onlyMine = signal(false);
  /** Hàng chờ duyệt theo cấp của chính người đang đăng nhập (thay màn Approvals cũ). */
  readonly pendingLevel = signal<'Leader' | 'GPS' | null>(null);

  readonly page = signal(1);
  readonly pageSize = signal(5);
  readonly highlightedId = signal<number | null>(null);
  readonly selectedDetail = signal<IssueRequestDetail | null>(null);
  /** Tồn khả dụng theo vật tư ở kho của phiếu đang xem, để đối chiếu với số yêu cầu. */
  readonly stockByMaterial = signal<Record<number, number>>({});

  readonly statusOptions = computed<ApprovalStatus[]>(() => {
    const all = Object.keys(ApprovalStatusInfo) as ApprovalStatus[];
    if (this.onlyMine() || this.auth.hasAnyRole([RoleCodes.Admin])) return all;
    if (this.auth.hasAnyRole([RoleCodes.Accounting, RoleCodes.Pm, RoleCodes.Leader])) {
      return all.filter((s) => s !== 'Draft');
    }
    if (this.auth.hasAnyRole([RoleCodes.Gps])) return ['LeaderApproved', 'GPSApproved', 'GPSRejected', 'CancelRequested'];
    if (this.auth.hasAnyRole([RoleCodes.WarehouseStaff])) return ['GPSApproved', 'CancelRequested'];
    return all;
  });

  readonly canCreate = computed(() => this.auth.hasAnyRole([RoleCodes.Admin, RoleCodes.Requester]));

  /**
   * Quyền duyệt lấy từ Permission động (System -> Roles); phiên cũ chưa có mảng
   * permissions thì mới xét theo role. Backend vẫn chốt lại ai được duyệt phiếu nào.
   */
  readonly canApproveAsLeader = computed(() =>
    this.permits('Approvals.Leader', [RoleCodes.Admin, RoleCodes.Leader]),
  );

  readonly canApproveAsGps = computed(() =>
    this.permits('Approvals.GPS', [RoleCodes.Admin, RoleCodes.Gps]),
  );

  /** Các cấp duyệt mà người đang đăng nhập lọc được hàng chờ. */
  readonly approvalLevels = computed<('Leader' | 'GPS')[]>(() => {
    const levels: ('Leader' | 'GPS')[] = [];
    if (this.canApproveAsLeader()) levels.push('Leader');
    if (this.canApproveAsGps()) levels.push('GPS');
    return levels;
  });

  readonly showOnlyMineToggle = computed(() =>
    this.auth.hasAnyRole([
      RoleCodes.Admin,
      RoleCodes.Leader,
      RoleCodes.Gps,
      RoleCodes.Accounting,
      RoleCodes.Pm,
      RoleCodes.WarehouseStaff,
    ]),
  );

  readonly canFilterDepartment = computed(() =>
    this.auth.hasAnyRole([RoleCodes.Admin, RoleCodes.Gps, RoleCodes.Accounting, RoleCodes.Pm, RoleCodes.WarehouseStaff]),
  );

  readonly totalPages = computed(() => Math.max(1, Math.ceil(this.totalCount() / this.pageSize())));

  readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    const cur = this.page();
    const start = Math.max(1, cur - 2);
    const end = Math.min(total, start + 4);
    const list: number[] = [];
    for (let p = Math.max(1, end - 4); p <= end; p++) list.push(p);
    return list;
  });

  readonly rangeLabel = computed(() => {
    const total = this.totalCount();
    if (total === 0) return 'Showing 0 of 0 records';
    const start = (this.page() - 1) * this.pageSize() + 1;
    const end = Math.min(total, start + this.rows().length - 1);
    return `Showing ${start}–${end} of ${total} records`;
  });

  readonly detailTimeline = computed<TimelineEntry[]>(() => {
    const d = this.selectedDetail();
    if (!d) return [];
    const entries: TimelineEntry[] = [];

    for (const a of [...d.approvals].reverse()) {
      const ok = a.decision === 'Approved';
      entries.push({
        title: `${a.approvalLevel} ${ok ? 'Approved' : 'Rejected'}`,
        at: a.createdAt,
        by: a.approverUserName,
        tone: ok ? 'green' : 'red',
        comment: a.comment,
      });
    }

    if (d.submittedAt) {
      entries.push({
        title: 'Submitted',
        at: d.submittedAt,
        by: d.requesterFullName || d.requesterUserName || 'Requester',
        tone: 'blue',
      });
    }

    entries.push({
      title: 'Request Created',
      at: d.createdAt,
      by: d.requesterFullName || d.requesterUserName || 'Requester',
      tone: 'ring',
    });

    return entries;
  });


  constructor() {
    this.organization.searchDepartments({ page: 1, pageSize: 100 }).subscribe({
      next: (res) => this.departments.set(res.items),
    });

    const params = this.route.snapshot.queryParamMap;
    if (params.get('mine') === '1' && this.showOnlyMineToggle()) {
      this.onlyMine.set(true);
    }
    const hl = Number(params.get('highlight'));
    if (Number.isFinite(hl) && hl > 0) {
      this.highlightedId.set(hl);
      this.selectById(hl);
    }
    this.load();
  }

  badgeLabel(status: ApprovalStatus, fulfillment?: string | null): string {
    if (status === 'GPSApproved') {
      if (fulfillment === 'Completed') return 'Issued';
      if (fulfillment === 'Picking' || fulfillment === 'PartiallyIssued') return 'Picking';
    }
    switch (status) {
      case 'Draft': return 'Draft';
      case 'Submitted': return 'Submitted';
      case 'LeaderApproved': return 'Leader Approved';
      case 'GPSApproved': return 'GPS Approved';
      case 'LeaderRejected': return 'Leader Rejected';
      case 'GPSRejected': return 'GPS Rejected';
      case 'Cancelled': return 'Cancelled';
      case 'CancelRequested': return 'Cancelling';
    }
  }

  badgeClass(status: ApprovalStatus, fulfillment?: string | null): string {
    if (status === 'GPSApproved') {
      if (fulfillment === 'Completed') return 'st-issued';
      if (fulfillment === 'Picking' || fulfillment === 'PartiallyIssued') return 'st-picking';
    }
    switch (status) {
      case 'GPSApproved': return 'st-gps';
      case 'CancelRequested':
      case 'LeaderApproved': return 'st-approved';
      case 'Submitted': return 'st-submit';
      case 'GPSRejected': return 'st-gps-cancel';
      case 'LeaderRejected':
      case 'Cancelled': return 'st-cancel';
      default: return 'st-draft';
    }
  }

  statusOptionLabel(status: ApprovalStatus): string {
    return ApprovalStatusInfo[status]?.label ?? status;
  }

  leaderText(row: { leaderUserName?: string | null; leaderFullName?: string | null }): string {
    return row.leaderUserName || row.leaderFullName || '—';
  }

  rowIndex(i: number): number {
    return (this.page() - 1) * this.pageSize() + i + 1;
  }




  /** Chỉ gọi API khi bấm Search / Enter; mọi ô lọc chỉ ghi vào signal. */
  applyFilters(): void {
    this.page.set(1);
    this.load();
  }

  resetFilters(): void {
    this.fRequestNumber.set('');
    this.fRequester.set('');
    this.fMaterial.set('');
    this.approvalStatus.set(null);
    this.departmentId.set(null);
    this.fromDate.set('');
    this.toDate.set('');
    this.onlyMine.set(false);
    this.pendingLevel.set(null);
    this.page.set(1);
    this.load();
  }

  goPage(p: number): void {
    if (p < 1 || p > this.totalPages() || p === this.page()) return;
    this.page.set(p);
    this.load();
  }

  /**
   * Số dòng mỗi trang do chiều cao khung bảng quyết định, thay cho ô
   * "Rows per page": chọn tay thì số dòng không khớp khung và bảng lại cuộn dọc.
   */
  onAutoRows(rows: number): void {
    if (this.pageSize() === rows) {
      return;
    }
    this.pageSize.set(rows);
    this.page.set(1);
    this.load();
  }

  selectRow(row: IssueRequestListItem): void {
    this.highlightedId.set(row.id);
    this.selectById(row.id);
  }

  /** D29: id đang chờ chi tiết, để phản hồi về trễ không ghi đè lựa chọn mới. */
  private pendingDetailId: number | null = null;

  selectById(id: number): void {
    this.pendingDetailId = id;
    this.loadingDetail.set(true);
    this.requests.getById(id).subscribe({
      next: (detail) => {
        if (this.pendingDetailId !== id) {
          return;
        }

        this.selectedDetail.set(detail);
        this.loadingDetail.set(false);
        this.loadStock(detail.warehouseId);
      },
      error: (err: unknown) => {
        this.loadingDetail.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  openFullDetail(id: number): void {
    void this.router.navigate(['/issue-requests', id]);
  }

  openCreateDialog(): void {
    this.dialog
      .open<IssueRequestFormPage, void, IssueRequestDetail | null>(IssueRequestFormPage, {
        width: '96vw',
        maxWidth: '1080px',
        maxHeight: '92vh',
        panelClass: 'inb-create-dlg-panel',
        autoFocus: false,
      })
      .afterClosed()
      .subscribe((created) => {
        if (created) {
          this.highlightedId.set(created.id);
          this.selectedDetail.set(created);
          this.loadStock(created.warehouseId);
          this.load();
        }
      });
  }

  /** Chỉ chính người tạo submit được — Backend EnsureOwner chặn cả Admin. */
  canSubmitDetail(d: IssueRequestDetail): boolean {
    return d.approvalStatus === 'Draft' && d.requesterUserId === this.auth.user()?.id;
  }

  canDeleteDraft(d: IssueRequestDetail): boolean {
    return (
      d.approvalStatus === 'Draft' &&
      (d.requesterUserId === this.auth.user()?.id || this.auth.hasRole(RoleCodes.Admin))
    );
  }

  deleteDraft(d: IssueRequestDetail): void {
    this.dialog
      .open<ReasonDialog, ReasonDialogData, string | null | undefined>(ReasonDialog, {
        width: '440px',
        data: {
          title: `Delete draft ${d.requestNumber}`,
          message: 'This draft request will be permanently deleted. Are you sure?',
          confirmLabel: 'Delete',
          reasonLabel: 'Note (optional)',
          reasonRequired: false,
          danger: true,
        },
      })
      .afterClosed()
      .subscribe((confirmed) => {
        if (confirmed === undefined) return;
        this.working.set(true);
        this.requests.deleteDraft(d.id).subscribe({
          next: () => {
            this.working.set(false);
            this.selectedDetail.set(null);
            this.highlightedId.set(null);
            void this.router.navigate([], {
              queryParams: { highlight: null },
              queryParamsHandling: 'merge',
              replaceUrl: true,
            });
            this.notifications.success(`Deleted draft request ${d.requestNumber}.`);
            this.load();
          },
          error: (err: unknown) => {
            this.working.set(false);
            this.notifications.error(toApiError(err).message);
          },
        });
      });
  }

  canLeaderDecide(d: IssueRequestDetail): boolean {
    return d.approvalStatus === 'Submitted' && this.canApproveAsLeader();
  }

  canGpsDecide(d: IssueRequestDetail): boolean {
    return d.approvalStatus === 'LeaderApproved' && this.canApproveAsGps();
  }

  /** Dòng trạng thái hiện thay nút khi phiếu không chờ thao tác của người này. */
  actionStateText(d: IssueRequestDetail): string {
    switch (d.approvalStatus) {
      case 'Draft': return 'Waiting for the requester to submit this request.';
      case 'Submitted': return 'Pending Leader approval.';
      case 'LeaderApproved': return 'Pending GPS approval.';
      case 'GPSApproved': return 'Approved — ready for picking.';
      case 'LeaderRejected': return 'Rejected by Leader.';
      case 'GPSRejected': return 'Rejected by GPS.';
      case 'Cancelled': return 'Request cancelled.';
      case 'CancelRequested': return 'Cancellation requested — waiting for the warehouse to confirm.';
    }
  }

  actionStateIcon(d: IssueRequestDetail): string {
    switch (d.approvalStatus) {
      case 'GPSApproved': return 'check_circle';
      case 'LeaderRejected':
      case 'GPSRejected':
      case 'Cancelled': return 'cancel';
      default: return 'hourglass_top';
    }
  }

  stockOf(materialId: number): number {
    return this.stockByMaterial()[materialId] ?? 0;
  }

  /** ok / low (không đủ cho số yêu cầu) / empty (hết hàng) — cùng quy ước với màn tạo phiếu. */
  stockTone(materialId: number, requestedQty: number): 'ok' | 'low' | 'empty' {
    const available = this.stockOf(materialId);
    if (available <= 0) return 'empty';
    if (requestedQty > available) return 'low';
    return 'ok';
  }

  /** Tồn khả dụng của cả kho phiếu đang xem, lấy một lần rồi tra theo materialId. */
  private loadStock(warehouseId: number | null | undefined): void {
    if (!warehouseId) {
      this.stockByMaterial.set({});
      return;
    }
    this.inventory.searchBalances({ page: 1, pageSize: 200 }, { warehouseId }).subscribe({
      next: (res) => {
        const map: Record<number, number> = {};
        for (const item of res.items) map[item.materialId] = item.availableQuantity;
        this.stockByMaterial.set(map);
      },
      error: () => this.stockByMaterial.set({}),
    });
  }

  private permits(code: string, fallbackRoles: readonly string[]): boolean {
    return this.auth.hasPermissionsLoaded()
      ? this.auth.hasPermission(code)
      : this.auth.hasAnyRole(fallbackRoles);
  }

  submitDraft(d: IssueRequestDetail): void {
    this.working.set(true);
    this.requests.submit(d.id).subscribe({
      next: (updated) => {
        this.working.set(false);
        this.selectedDetail.set(updated);
        this.loadStock(updated.warehouseId);
        this.notifications.success(`Submitted request ${updated.requestNumber} for approval.`);
        this.load();
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  leaderApprove(d: IssueRequestDetail): void {
    this.decide(
      d,
      {
        title: `Approve ${d.requestNumber}`,
        message: 'Approving will reserve the budgeted amount for this request.',
        reasonRequired: false,
        reasonLabel: 'Comment (optional)',
        confirmLabel: 'Approve',
      },
      (comment) => this.requests.leaderApprove(d.id, comment),
      'Request approved.',
    );
  }

  leaderReject(d: IssueRequestDetail): void {
    this.decide(
      d,
      {
        title: `Reject ${d.requestNumber}`,
        message: 'Rejecting at this step does not deduct any budget.',
        reasonRequired: true,
        reasonLabel: 'Rejection reason',
        confirmLabel: 'Reject',
        danger: true,
      },
      (comment) => this.requests.leaderReject(d.id, comment!),
      'Request rejected.',
    );
  }

  gpsApprove(d: IssueRequestDetail): void {
    this.decide(
      d,
      {
        title: `GPS approve ${d.requestNumber}`,
        message: 'Budget was already reserved at the Leader step, so no additional deduction will occur.',
        reasonRequired: false,
        reasonLabel: 'Comment (optional)',
        confirmLabel: 'Approve',
      },
      (comment) => this.requests.gpsApprove(d.id, comment),
      'Approved; request is now ready for picking.',
    );
  }

  gpsReject(d: IssueRequestDetail): void {
    this.decide(
      d,
      {
        title: `GPS reject ${d.requestNumber}`,
        message: 'The reserved budget amount will be released.',
        reasonRequired: true,
        reasonLabel: 'Rejection reason',
        confirmLabel: 'Reject & Release Budget',
        danger: true,
      },
      (comment) => this.requests.gpsReject(d.id, comment!),
      'Request rejected and budget released.',
    );
  }

  /** Hỏi lý do rồi gọi API; xong thì nạp lại cả phiếu đang xem lẫn danh sách. */
  private decide(
    d: IssueRequestDetail,
    data: ReasonDialogData,
    action: (comment: string | null) => Observable<IssueRequestDetail>,
    successMessage: string,
  ): void {
    this.dialog
      .open(ReasonDialog, { data })
      .afterClosed()
      .subscribe((comment: string | null | undefined) => {
        if (comment === undefined) return;

        this.working.set(true);

        action(comment).subscribe({
          next: (updated) => {
            this.working.set(false);
            this.selectedDetail.set(updated);
            this.loadStock(updated.warehouseId);
            this.notifications.success(`${successMessage} (${updated.requestNumber})`);
            this.load();
          },
          error: (err: unknown) => {
            this.working.set(false);
            this.notifications.error(toApiError(err).message);
            // Ai đó vừa xử lý trước thì nạp lại cho khỏi nhìn trạng thái cũ.
            this.selectById(d.id);
            this.load();
          },
        });
      });
  }

  /** Thời điểm in, in ở chân phiếu. */
  printedAt = new Date();

  /**
   * In phiếu kèm Request QR (phần .print-voucher). Ảnh QR được tải qua HttpClient,
   * nên đợi một nhịp để ảnh có mặt trong DOM trước khi mở hộp thoại in.
   */
  printVoucher(): void {
    this.printedAt = new Date();
    void waitForPrintImages().then(() => window.print());
  }

  /** Tên quỹ ngân sách áp dụng cho đơn / dòng vật tư (ví dụ FY2026 · PROD). */
  budgetPoolLabel(d: IssueRequestDetail, line?: IssueRequestLine): string {
    if (line && !line.budgetRequired) {
      return 'Exempt';
    }
    const period = d.budgetPeriodCode || '—';
    const dept = d.departmentCode || d.departmentName || '—';
    return `${period} · ${dept}`;
  }

  /** Trạng thái trừ ngân sách của từng dòng vật tư. */
  budgetStatusInfo(
    d: IssueRequestDetail,
    line: IssueRequestLine,
  ): { label: string; tone: 'exempt' | 'pending' | 'reserved' | 'consumed' | 'released' } {
    if (!line.budgetRequired) {
      return { label: 'Exempt', tone: 'exempt' };
    }
    if (d.fulfillmentStatus === 'Completed') {
      return { label: 'Consumed', tone: 'consumed' };
    }
    if (d.approvalStatus === 'LeaderApproved' || d.approvalStatus === 'GPSApproved' || d.approvalStatus === 'CancelRequested') {
      return { label: 'Reserved', tone: 'reserved' };
    }
    if (
      d.approvalStatus === 'LeaderRejected' ||
      d.approvalStatus === 'GPSRejected' ||
      d.approvalStatus === 'Cancelled'
    ) {
      return { label: 'Released', tone: 'released' };
    }
    return { label: 'Pending', tone: 'pending' };
  }

  exportDetailCsv(d: IssueRequestDetail): void {
    const header = [
      'No.',
      'MaterialCode',
      'MaterialName',
      'UoM',
      'Quantity',
      'UnitPrice',
      'Amount',
      'WBS',
      'CostCenter',
    ];
    const lines = d.lines.map((l, idx) => [
      idx + 1,
      l.materialCode ?? '',
      `"${(l.materialName ?? '').replace(/"/g, '""')}"`,
      l.uomCode ?? '',
      l.requestedQuantity,
      l.unitPrice,
      l.totalAmount,
      l.budgetRequired ? (d.wbsCode ?? '') : 'Exempt',
      d.costCenterCode ?? '',
    ]);
    const csv = '\uFEFF' + [header.join(','), ...lines.map((r) => r.join(','))].join('\r\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `${d.requestNumber}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }

  load(): void {
    this.loading.set(true);
    const query: PagedQuery = {
      page: this.page(),
      pageSize: this.pageSize(),
      sortBy: 'createdAt',
      sortDir: 'desc',
    };

    this.requests
      .search(query, {
        approvalStatus: this.approvalStatus(),
        departmentId: this.departmentId(),
        fromDate: this.fromDate() || null,
        toDate: this.toDate() || null,
        requesterUserId: this.onlyMine() ? (this.auth.user()?.id ?? null) : null,
        pendingForLevel: this.pendingLevel(),
        requestNumber: this.fRequestNumber().trim() || null,
        requester: this.fRequester().trim() || null,
        material: this.fMaterial().trim() || null,
      })
      .subscribe({
        next: (result) => {
          this.rows.set(result.items);
          this.totalCount.set(result.totalCount);
          this.loading.set(false);
          // D29: khung chi tiết phải đi theo danh sách. Phiếu đang mở không
          // còn trong kết quả mới thì chuyển sang dòng đầu — để nguyên thì
          // người dùng lọc sang trạng thái khác vẫn thấy phiếu cũ và bấm nút
          // trên đó.
          const current = this.highlightedId() ?? this.selectedDetail()?.id ?? null;
          const stillHere = current !== null && result.items.some((r) => r.id === current);

          if (stillHere) {
            return;
          }

          if (result.items.length === 0) {
            this.pendingDetailId = null;
            this.highlightedId.set(null);
            this.selectedDetail.set(null);
            return;
          }

          this.highlightedId.set(result.items[0].id);
          this.selectById(result.items[0].id);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          this.notifications.error(toApiError(error).message);
        },
      });
  }
}
