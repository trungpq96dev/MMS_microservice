import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { BudgetPreview } from '../../../core/models/budget.models';
import {
  FulfillmentStatusLabels,
  IssueRequestDetail,
} from '../../../core/models/issue-request.models';
import { toApiError } from '../../../core/services/api-error';
import { IssueRequestsService } from '../../../core/services/issue-requests.service';
import { waitUntil } from '../../../core/services/wait-until';
import { NotificationService } from '../../../core/services/notification.service';
import { ReasonDialog, ReasonDialogData } from '../../../shared/components/reason-dialog/reason-dialog';
import { QrCode } from '../../../shared/components/qr-code/qr-code';
import { StatusChip } from '../../../shared/components/status-chip/status-chip';

@Component({
  selector: 'app-issue-request-detail',
  imports: [
    RouterLink,
    DecimalPipe,
    DatePipe,
    StatusChip,
    QrCode,
    MatCardModule,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatDividerModule,
    MatTooltipModule,
    MatProgressBarModule,
  ],
  templateUrl: './issue-request-detail.html',
  styleUrl: './issue-request-detail.scss',
})
export class IssueRequestDetailPage {
  private readonly requests = inject(IssueRequestsService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  /** Lấy từ route param nhờ withComponentInputBinding. */
  readonly id = input.required<string>();

  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly request = signal<IssueRequestDetail | null>(null);
  readonly budgetPreview = signal<BudgetPreview | null>(null);

  readonly lineColumns = [
    'lineNumber',
    'material',
    'quantity',
    'unitPrice',
    'totalAmount',
    'wbs',
    'costCenter',
    'flags',
  ];

  readonly isOwner = computed(() => this.request()?.requesterUserId === this.auth.user()?.id);

  /** Chủ request submit được khi còn là bản nháp. */
  readonly canSubmit = computed(
    () => this.request()?.approvalStatus === 'Draft' && this.isOwner(),
  );

  readonly canLeaderDecide = computed(
    () =>
      this.request()?.approvalStatus === 'Submitted' &&
      // E36: đúng mã quyền endpoint duyệt cấp 1 đòi.
      this.auth.hasPermission('Approvals.Leader'),
  );

  readonly canGpsDecide = computed(
    () =>
      this.request()?.approvalStatus === 'LeaderApproved' &&
      this.auth.hasPermission('Approvals.GPS'),
  );

  /** OQ-02: hủy được tới trước khi GPS duyệt. */
  readonly canCancel = computed(() => {
    const status = this.request()?.approvalStatus;

    // GPS đã duyệt mà chưa ai lấy hàng thì vẫn xin hủy được; kho là nơi quyết định.
    const approvedNotPicked =
      status === 'GPSApproved' && this.request()?.fulfillmentStatus === 'NotStarted';

    if (status !== 'Draft' && status !== 'Submitted' && status !== 'LeaderApproved' && !approvedNotPicked) {
      return false;
    }

    return this.isOwner() || this.auth.hasPermission('Approvals.GPS');
  });

  constructor() {
    queueMicrotask(() => this.load());
  }

  fulfillmentLabel(status: keyof typeof FulfillmentStatusLabels): string {
    return FulfillmentStatusLabels[status] ?? status;
  }

  submit(): void {
    this.run(this.requests.submit(this.requestId), 'Request submitted for Leader approval.');
  }

  leaderApprove(): void {
    this.askThenRun(
      {
        title: 'Approve Request',
        message:
          'Approving will reserve the budgeted amount for this request. It will not be deducted again at the GPS approval step.',
        reasonRequired: false,
        reasonLabel: 'Comment (optional)',
        confirmLabel: 'Approve',
      },
      (comment) => this.requests.leaderApprove(this.requestId, comment),
      'Request approved and budget reserved.',
    );
  }

  leaderReject(): void {
    this.askThenRun(
      {
        title: 'Reject Request',
        message: 'Rejecting at this step does not deduct any budget.',
        reasonRequired: true,
        reasonLabel: 'Rejection reason',
        confirmLabel: 'Reject',
        danger: true,
      },
      (comment) => this.requests.leaderReject(this.requestId, comment!),
      'Request rejected.',
    );
  }

  gpsApprove(): void {
    this.askThenRun(
      {
        title: 'GPS Approve Request',
        message: 'Budget was already reserved at the Leader step, so no additional deduction will occur.',
        reasonRequired: false,
        reasonLabel: 'Comment (optional)',
        confirmLabel: 'Approve',
      },
      (comment) => this.requests.gpsApprove(this.requestId, comment),
      'Approved; request is now ready for picking.',
    );
  }

  gpsReject(): void {
    this.askThenRun(
      {
        title: 'GPS Reject Request',
        message: 'The entire reserved budget amount will be released once.',
        reasonRequired: true,
        reasonLabel: 'Rejection reason',
        confirmLabel: 'Reject & Release Budget',
        danger: true,
      },
      (comment) => this.requests.gpsReject(this.requestId, comment!),
      'Request rejected and budget released.',
    );
  }

  cancel(): void {
    this.askThenRun(
      {
        title: 'Cancel Request',
        message:
          'Any reserved budget for this request will be released. If it was already sent to the warehouse, the warehouse must confirm first.',
        reasonRequired: true,
        reasonLabel: 'Cancellation reason',
        confirmLabel: 'Cancel Request',
        danger: true,
      },
      (reason) => this.requests.cancel(this.requestId, reason!),
      'Cancellation submitted.',
    );
  }

  private get requestId(): number {
    return Number(this.id());
  }

  private askThenRun(
    data: ReasonDialogData,
    action: (reason: string | null) => Observable<IssueRequestDetail>,
    successMessage: string,
  ): void {
    this.dialog
      .open(ReasonDialog, { data })
      .afterClosed()
      .subscribe((reason: string | null | undefined) => {
        // undefined = đóng hộp thoại; null = xác nhận mà không nhập ghi chú.
        if (reason === undefined) {
          return;
        }

        this.run(action(reason), successMessage);
      });
  }

  private run(action: Observable<IssueRequestDetail>, successMessage: string): void {
    this.busy.set(true);

    action.subscribe({
      next: (updated) => {
        this.request.set(updated);
        this.busy.set(false);
        this.notifications.success(successMessage);
        this.loadBudgetPreview();
        this.followCancellation(updated);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        const apiError = toApiError(error);
        this.notifications.error(apiError.message);

        // Trạng thái đã đổi ở nơi khác thì tải lại để người dùng thấy thực tế.
        if (apiError.code === 'REQUEST_ALREADY_DECIDED' || apiError.code === 'INVALID_STATUS_TRANSITION') {
          this.load();
        }
      },
    });
  }

  private load(): void {
    this.loading.set(true);

    this.requests.getById(this.requestId).subscribe({
      next: (request) => {
        this.request.set(request);
        this.loading.set(false);
        this.loadBudgetPreview();
        this.followCancellation(request);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(error).message);
        void this.router.navigate(['/issue-requests']);
      },
    });
  }

  /** Phiếu đang chờ kho trả lời thì tự cập nhật khi có kết quả. */
  private followCancellation(request: IssueRequestDetail): void {
    if (request.approvalStatus !== 'CancelRequested') {
      return;
    }

    waitUntil(() => this.requests.getById(request.id), (r) => r.approvalStatus !== 'CancelRequested')
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((settled) => {
        // Người dùng có thể đã mở phiếu khác trên cùng màn.
        if (this.requestId === settled.id) {
          this.request.set(settled);
          this.loadBudgetPreview();
        }
      });
  }

  private loadBudgetPreview(): void {
    this.requests.getBudgetPreview(this.requestId).subscribe({
      next: (preview) => this.budgetPreview.set(preview),
      error: () => this.budgetPreview.set(null),
    });
  }
}
