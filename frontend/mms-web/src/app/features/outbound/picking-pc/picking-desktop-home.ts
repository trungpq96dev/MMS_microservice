import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTabsModule } from '@angular/material/tabs';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Observable, forkJoin } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { Department } from '../../../core/models/master-data.models';
import { PickingBoard, PickingDesktopLine } from '../../../core/models/picking.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { PickingRealtimeService } from '../../../core/services/picking-realtime.service';
import { PickingService } from '../../../core/services/picking.service';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import {
  ReasonDialog,
  ReasonDialogData,
} from '../../../shared/components/reason-dialog/reason-dialog';
import { ShortageReasonSelectComponent } from '../../../shared/components/shortage-reason-select';

type LineStatusKind = 'pending' | 'doing' | 'done' | 'short';

function toLocalIsoDate(d: Date): string {
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
}

/**
 * Picking (PC): 2 tab phẳng (Pending Picking / Issued), tìm theo đơn, bấm Claim
 * ở cột đầu tiên, nhập thẳng Qty Actual & Reason trên khung view, tô đỏ các dòng
 * quá ngày Plan Issue Date (không có cột tiền, không cuộn dọc).
 */
@Component({
  selector: 'app-picking-desktop-home',
  imports: [
    AutoRowsDirective,
    DatePipe,
    DecimalPipe,
    FilterBarComponent,
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatDialogModule,
    MatIconModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatTabsModule,
    MatTooltipModule,
    ShortageReasonSelectComponent,
  ],
  templateUrl: './picking-desktop-home.html',
  styleUrls: ['./picking.scss', './picking-desktop-home.scss'],
})
export class PickingDesktopHomePage {
  private readonly picking = inject(PickingService);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly auth = inject(AuthService);
  private readonly realtime = inject(PickingRealtimeService);
  private readonly destroyRef = inject(DestroyRef);

  private readonly todayIso = toLocalIsoDate(new Date());

  protected readonly loading = signal(true);
  protected readonly activeTab = signal(0);
  protected readonly busyRequestId = signal<number | null>(null);
  protected readonly rows = signal<PickingDesktopLine[]>([]);
  protected readonly issuedRows = signal<PickingDesktopLine[]>([]);
  protected readonly departments = signal<Department[]>([]);

  protected readonly pageIndex = signal(0);
  protected readonly pageSize = signal(10);
  protected readonly issuedPageIndex = signal(0);
  protected readonly issuedPageSize = signal(10);

  // Bộ lọc dùng chung cho cả 2 tab.
  protected readonly draftRequestNumber = signal('');
  protected readonly draftPart = signal('');
  protected readonly fRequestNumber = signal('');
  protected readonly fPart = signal('');
  protected readonly departmentId = signal<number | null>(null);
  protected readonly statusFilter = signal<'All' | LineStatusKind>('All');

  protected readonly canForceRelease = computed(() =>
    this.auth.hasPermission('Picking.ForceRelease'),
  );

  /** Gợi ý mã đơn theo đúng tab đang mở (chưa picking / đã xuất). */
  protected readonly requestNumbers = computed(() => {
    const source = this.activeTab() === 0 ? this.rows() : this.issuedRows();
    const seen = new Set<string>();
    const list: string[] = [];
    for (const r of source) {
      if (!seen.has(r.requestNumber)) {
        seen.add(r.requestNumber);
        list.push(r.requestNumber);
      }
    }
    return list;
  });

  protected readonly filteredRows = computed(() => this.filterList(this.rows(), false));
  protected readonly filteredIssuedRows = computed(() => this.filterList(this.issuedRows(), true));

  protected readonly pagedRows = computed(() => {
    const size = this.pageSize();
    const start = this.pageIndex() * size;
    return this.filteredRows().slice(start, start + size);
  });

  protected readonly pagedIssuedRows = computed(() => {
    const size = this.issuedPageSize();
    const start = this.issuedPageIndex() * size;
    return this.filteredIssuedRows().slice(start, start + size);
  });

  constructor() {
    this.loadDepartments();
    this.load();

    effect((onCleanup) => {
      const ids = [...new Set(this.rows().map((r) => r.issueRequestId))];
      const unwatchers = ids.map((id) =>
        this.realtime.watch(id, () => {
          if (this.busyRequestId() !== id) {
            this.refreshBoardInPlace(id);
          }
        }),
      );
      onCleanup(() => unwatchers.forEach((fn) => fn()));
    });

    this.destroyRef.onDestroy(() => undefined);
  }

  protected load(): void {
    this.loading.set(true);
    forkJoin({
      pending: this.picking.desktopLines('Pending'),
      issued: this.picking.desktopLines('Issued'),
    }).subscribe({
      next: ({ pending, issued }) => {
        this.rows.set(pending);
        this.issuedRows.set(issued);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  protected onTabChange(index: number): void {
    this.activeTab.set(index);
    if (index === 1 && (this.statusFilter() === 'pending' || this.statusFilter() === 'doing')) {
      this.statusFilter.set('All');
    }
  }

  protected applyFilters(): void {
    this.fRequestNumber.set(this.draftRequestNumber().trim());
    this.fPart.set(this.draftPart().trim());
    this.pageIndex.set(0);
    this.issuedPageIndex.set(0);
  }

  protected resetFilters(): void {
    this.draftRequestNumber.set('');
    this.draftPart.set('');
    this.fRequestNumber.set('');
    this.fPart.set('');
    this.departmentId.set(null);
    this.statusFilter.set('All');
    this.pageIndex.set(0);
    this.issuedPageIndex.set(0);
  }

  protected onPageChange(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
  }

  protected onIssuedPageChange(event: PageEvent): void {
    this.issuedPageIndex.set(event.pageIndex);
  }

  protected onAutoRows(rows: number): void {
    this.pageSize.set(rows);
    const maxPage = Math.max(0, Math.ceil(this.filteredRows().length / rows) - 1);
    if (this.pageIndex() > maxPage) {
      this.pageIndex.set(maxPage);
    }
  }

  protected onIssuedAutoRows(rows: number): void {
    this.issuedPageSize.set(rows);
    const maxPage = Math.max(0, Math.ceil(this.filteredIssuedRows().length / rows) - 1);
    if (this.issuedPageIndex() > maxPage) {
      this.issuedPageIndex.set(maxPage);
    }
  }

  protected isFirstOfOrder(list: PickingDesktopLine[], index: number): boolean {
    return index === 0 || list[index - 1].issueRequestId !== list[index].issueRequestId;
  }

  /** Số dòng liên tiếp thuộc cùng 1 đơn trên trang hiện tại để gộp 2 cột đầu (rowspan). */
  protected orderRowSpan(list: PickingDesktopLine[], index: number): number {
    const id = list[index]?.issueRequestId;
    let count = 1;
    while (index + count < list.length && list[index + count].issueRequestId === id) {
      count++;
    }
    return count;
  }

  protected isOrderOverdue(list: PickingDesktopLine[], index: number, issued = false): boolean {
    const span = this.orderRowSpan(list, index);
    for (let k = 0; k < span; k++) {
      const r = list[index + k];
      if (issued ? this.isIssuedLate(r) : this.isPendingOverdue(r)) {
        return true;
      }
    }
    return false;
  }

  /** Quá ngày Plan Issue Date (chưa xuất mà plan < hôm nay). */
  protected isPendingOverdue(row: PickingDesktopLine): boolean {
    return !!row.planIssueDate && row.planIssueDate < this.todayIso;
  }

  /** Xuất trễ hơn ngày Plan Issue Date (ngày thực xuất > plan). */
  protected isIssuedLate(row: PickingDesktopLine): boolean {
    if (!row.planIssueDate || !row.pickingDateTime) {
      return false;
    }
    const issuedDay = toLocalIsoDate(new Date(row.pickingDateTime));
    return issuedDay > row.planIssueDate;
  }

  protected actualLimit(row: PickingDesktopLine): number {
    return Math.max(0, Math.min(row.requestedQuantity, row.availableStock));
  }

  protected lineStatusKind(row: PickingDesktopLine, issued = false): LineStatusKind {
    if (row.scannedQuantity >= row.requestedQuantity) return 'done';
    if (!issued && row.shortageReasonId) return 'done';
    if (issued) return 'short';
    if (row.scannedQuantity > 0 || row.isClaimed) return 'doing';
    return 'pending';
  }

  protected lineStatusLabel(row: PickingDesktopLine, issued = false): string {
    switch (this.lineStatusKind(row, issued)) {
      case 'done':
        return 'Done';
      case 'short':
        return 'Short';
      case 'doing':
        return 'Picking';
      default:
        return 'Not started';
    }
  }

  /** Trạng thái cấp đơn (tính trên toàn bộ dòng của đơn, không chỉ riêng trang hiện tại). */
  protected orderStatusKind(row: PickingDesktopLine, issued = false): 'pending' | 'doing' | 'done' {
    if (issued) {
      return 'done';
    }
    const orderLines = this.rows().filter((r) => r.issueRequestId === row.issueRequestId);
    if (
      orderLines.length > 0 &&
      orderLines.every((r) => r.scannedQuantity >= r.requestedQuantity || !!r.shortageReasonId)
    ) {
      return 'done';
    }
    if (row.isClaimed || orderLines.some((r) => r.scannedQuantity > 0 || r.shortageReasonId)) {
      return 'doing';
    }
    return 'pending';
  }

  protected orderStatusLabel(row: PickingDesktopLine, issued = false): string {
    if (issued) {
      return 'Issued';
    }
    switch (this.orderStatusKind(row, false)) {
      case 'done':
        return 'Done';
      case 'doing':
        return 'Picking';
      default:
        return 'Not started';
    }
  }

  protected claim(row: PickingDesktopLine): void {
    this.mutate(
      row.issueRequestId,
      this.picking.claim(row.requestNumber),
      `Claimed ${row.requestNumber} for picking.`,
    );
  }

  protected quickFill(row: PickingDesktopLine): void {
    if (!row.canEdit || this.busyRequestId() === row.issueRequestId) {
      return;
    }
    const target = this.actualLimit(row);
    if (target <= row.scannedQuantity) {
      return;
    }
    this.mutate(
      row.issueRequestId,
      this.picking.setLineActualQuantity(row.issueRequestId, row.issueRequestDetailId, target),
      `${row.materialCode}: Qty Actual = ${target} ${row.uomCode}.`,
    );
  }

  protected setActual(row: PickingDesktopLine, input: HTMLInputElement): void {
    if (!row.canEdit) {
      input.value = String(row.scannedQuantity);
      return;
    }

    const parsed = Number(input.value);
    if (!Number.isFinite(parsed) || parsed < 0) {
      input.value = String(row.scannedQuantity);
      this.notifications.error('Qty Actual must be a number greater than or equal to 0.');
      return;
    }

    if (parsed > row.requestedQuantity) {
      input.value = String(row.scannedQuantity);
      this.notifications.error(
        `${row.materialCode}: Qty Actual (${parsed}) cannot exceed requested Qty (${row.requestedQuantity} ${row.uomCode}).`,
      );
      return;
    }

    if (parsed > row.availableStock) {
      input.value = String(row.scannedQuantity);
      this.notifications.error(
        `${row.materialCode}: Qty Actual (${parsed}) exceeds available stock (${row.availableStock} ${row.uomCode}).`,
      );
      return;
    }

    if (parsed === row.scannedQuantity) {
      return;
    }

    this.mutate(
      row.issueRequestId,
      this.picking.setLineActualQuantity(row.issueRequestId, row.issueRequestDetailId, parsed),
      `${row.materialCode}: Qty Actual = ${parsed} ${row.uomCode}.`,
    );
  }

  protected setReason(row: PickingDesktopLine, reasonId: number | null): void {
    if (!row.canEdit || row.scannedQuantity >= row.requestedQuantity || reasonId === row.shortageReasonId) {
      return;
    }

    this.mutate(
      row.issueRequestId,
      this.picking.setLineShortageReason(row.issueRequestId, row.issueRequestDetailId, reasonId),
      reasonId
        ? `Shortage reason saved for ${row.materialCode}.`
        : `Cleared shortage reason for ${row.materialCode}.`,
    );
  }

  protected canFinishOrder(row: PickingDesktopLine): boolean {
    return row.canCompleteRequest || row.canCloseShortRequest;
  }

  protected finish(row: PickingDesktopLine): void {
    if (row.canCompleteRequest) {
      this.mutate(
        row.issueRequestId,
        this.picking.complete(row.issueRequestId, false, null),
        `Completed picking for ${row.requestNumber}.`,
      );
      return;
    }

    if (row.canCloseShortRequest) {
      this.mutate(
        row.issueRequestId,
        this.picking.complete(row.issueRequestId, true, null),
        `Completed picking for ${row.requestNumber}.`,
      );
      return;
    }

    this.notifications.error('All parts must be Done before finishing this order.');
  }

  protected release(row: PickingDesktopLine): void {
    this.mutate(
      row.issueRequestId,
      this.picking.release(row.issueRequestId, null),
      `Released picking session for ${row.requestNumber}.`,
    );
  }

  protected forceRelease(row: PickingDesktopLine): void {
    this.ask({
      title: `Force release — ${row.requestNumber}`,
      message: `${row.claimedByFullName ?? 'Another user'} currently holds this order. Enter a reason to take it back.`,
      reasonLabel: 'Reason',
      confirmLabel: 'Force Release',
      reasonRequired: true,
      danger: true,
    }).subscribe((reason) => {
      if (reason?.trim()) {
        this.mutate(
          row.issueRequestId,
          this.picking.forceRelease(row.issueRequestId, reason.trim()),
          `Force-released ${row.requestNumber}.`,
        );
      }
    });
  }

  private filterList(source: PickingDesktopLine[], issued: boolean): PickingDesktopLine[] {
    const reqTerm = this.fRequestNumber().trim().toLowerCase();
    const partTerm = this.fPart().trim().toLowerCase();
    const deptCode = this.departmentId() !== null ? this.departmentCode(this.departmentId()!) : null;
    const status = this.statusFilter();

    return source.filter((row) => {
      if (deptCode && row.departmentCode !== deptCode) {
        return false;
      }
      if (
        reqTerm &&
        !row.requestNumber.toLowerCase().includes(reqTerm) &&
        !(row.transactionNumber ?? '').toLowerCase().includes(reqTerm)
      ) {
        return false;
      }
      if (
        partTerm &&
        !row.materialCode.toLowerCase().includes(partTerm) &&
        !row.materialName.toLowerCase().includes(partTerm)
      ) {
        return false;
      }
      if (status !== 'All' && this.lineStatusKind(row, issued) !== status) {
        return false;
      }
      return true;
    });
  }

  private mutate(requestId: number, call: Observable<PickingBoard>, successMsg: string): void {
    this.busyRequestId.set(requestId);
    call.subscribe({
      next: (board) => {
        this.busyRequestId.set(null);
        this.applyBoardToRows(board);
        this.notifications.success(successMsg);
      },
      error: (err: unknown) => {
        this.busyRequestId.set(null);
        this.notifications.error(toApiError(err).message);
        this.refreshBoardInPlace(requestId);
      },
    });
  }

  private refreshBoardInPlace(requestId: number): void {
    this.picking.getBoard(requestId).subscribe({
      next: (board) => this.applyBoardToRows(board),
      error: () => undefined,
    });
  }

  private applyBoardToRows(board: PickingBoard): void {
    if (board.transaction) {
      this.rows.update((list) => list.filter((r) => r.issueRequestId !== board.issueRequestId));
      this.picking.desktopLines('Issued').subscribe({
        next: (issued) => this.issuedRows.set(issued),
        error: () => undefined,
      });
      return;
    }

    const session = board.session;
    const isClaimed = !!session?.isActive;
    const isMine = isClaimed && !!session?.isMine;
    const lineById = new Map(board.lines.map((l) => [l.issueRequestDetailId, l]));

    const lastScanByLine = new Map<number, string>();
    for (const sc of board.scans) {
      if (sc.isVoided) continue;
      const prev = lastScanByLine.get(sc.issueRequestDetailId);
      if (!prev || sc.createdAt > prev) {
        lastScanByLine.set(sc.issueRequestDetailId, sc.createdAt);
      }
    }

    this.rows.update((list) =>
      list.map((r) => {
        if (r.issueRequestId !== board.issueRequestId) {
          return r;
        }
        const line = lineById.get(r.issueRequestDetailId);
        if (!line) {
          return r;
        }
        const pickingDt =
          lastScanByLine.get(r.issueRequestDetailId) ??
          session?.lastScanAt ??
          session?.claimedAt ??
          r.pickingDateTime;

        return {
          ...r,
          fulfillmentStatus: board.fulfillmentStatus,
          availableStock: line.availableStock,
          requestedQuantity: line.requestedQuantity,
          scannedQuantity: line.scannedQuantity,
          shortageReasonId: line.shortageReasonId,
          shortageReasonCode: line.shortageReasonCode,
          shortageReasonName: line.shortageReasonName,
          claimedByUserId: isClaimed ? session!.claimedByUserId : null,
          claimedByFullName: isClaimed ? session!.claimedByFullName : null,
          sessionClaimedAt: isClaimed ? session!.claimedAt : null,
          sessionExpiresAt: isClaimed ? session!.expiresAt : null,
          pickingDateTime: pickingDt,
          isClaimed,
          isMine,
          isComplete: line.isComplete,
          isSettled: line.isSettled,
          canEdit: isMine,
          canCompleteRequest: board.canComplete,
          canCloseShortRequest: board.canCloseShort,
        };
      }),
    );
  }

  private ask(data: ReasonDialogData) {
    return this.dialog.open(ReasonDialog, { data }).afterClosed();
  }

  private departmentCode(id: number): string | null {
    return this.departments().find((d) => d.id === id)?.code ?? null;
  }

  private loadDepartments(): void {
    this.organization
      .searchDepartments({ page: 1, pageSize: 100, sortBy: 'code', sortDir: 'asc' })
      .subscribe({ next: (res) => this.departments.set(res.items) });
  }
}
