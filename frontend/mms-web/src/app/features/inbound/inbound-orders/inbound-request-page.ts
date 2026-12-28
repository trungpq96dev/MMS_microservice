import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { RoleCodes } from '../../../core/models/auth.models';
import {
  InboundRequestDetail,
  InboundRequestLine,
  InboundRequestListItem,
  InboundStatusOptions,
  InboundWorkflowStatus,
} from '../../../core/models/inbound-request.models';
import { PackageItem } from '../../../core/models/inventory.models';
import { Supplier } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { InboundRequestsService } from '../../../core/services/inbound-requests.service';
import { MasterCatalogService } from '../../../core/services/master-catalog.service';
import { waitUntil } from '../../../core/services/wait-until';
import { NotificationService } from '../../../core/services/notification.service';
import { ShortageReasonSelectComponent } from '../../../shared/components/shortage-reason-select';
import { QrCode } from '../../../shared/components/qr-code/qr-code';
import { buildPackageLabelViews } from '../../../shared/package-labels';
import { waitForPrintImages } from '../../../shared/print';
import { InboundCreateDialog } from './inbound-create-dialog';
import { FilterBarComponent } from '../../../shared/components/filter-bar';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

interface InboundTimelineEntry {
  title: string;
  at: string;
  by: string;
  tone: 'green' | 'blue' | 'red' | 'ring';
  comment?: string | null;
}

interface ReceiveLineInput {
  detailId: number;
  receivedQuantity: number;
  rejectedQuantity: number;
  damagedQuantity: number;
  discrepancyReason: string;
  /** Lý do nhận thiếu, chọn từ master; chỉ cần khi đóng phiếu còn thiếu. */
  shortageReasonId: number | null;
}

@Component({
  selector: 'app-inbound-request-page',
  imports: [
    AutoRowsDirective,
    FilterBarComponent,
    DatePipe,
    DecimalPipe,
    FormsModule,
    QrCode,
    MatButtonModule,
    MatDialogModule,
    MatIconModule,
    MatMenuModule,
    MatProgressBarModule,
    MatTooltipModule,
    ShortageReasonSelectComponent,
  ],
  templateUrl: './inbound-request-page.html',
  styleUrl: './inbound-request-page.scss',
})
export class InboundRequestPage {
  private readonly service = inject(InboundRequestsService);
  private readonly catalog = inject(MasterCatalogService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly dialog = inject(MatDialog);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly statusFilterOptions = InboundStatusOptions;
  protected readonly loading = signal(false);
  protected readonly loadingDetail = signal(false);
  protected readonly working = signal(false);

  protected readonly suppliers = signal<Supplier[]>([]);
  protected readonly rows = signal<InboundRequestListItem[]>([]);
  protected readonly totalCount = signal(0);

  // Filters
  // Lọc theo từng cột, thay cho ô tìm kiếm gộp cũ: ô gộp nhận một chuỗi rồi
  // OR qua mọi cột (kể cả sang bảng chi tiết vật tư) nên mỗi lần gõ là quét
  // toàn bộ; lọc theo cột chỉ chạm đúng cột cần tìm. Nhà cung cấp vẫn dùng
  // select ở thanh lọc vì chọn theo danh sách chính xác hơn gõ tay.
  protected readonly fRequestNumber = signal('');
  protected readonly fMaterial = signal('');
  protected readonly fPoNumber = signal('');
  protected readonly fCreatedBy = signal('');
  protected readonly supplierId = signal<number | null>(null);
  protected readonly statusFilter = signal<InboundWorkflowStatus | null>(null);
  protected readonly fromDate = signal('');
  protected readonly toDate = signal('');
  protected readonly onlyMine = signal(false);

  // Paging
  protected readonly page = signal(1);
  protected readonly pageSize = signal(5);

  // Detail Tier 2
  protected readonly selected = signal<InboundRequestDetail | null>(null);
  protected readonly packages = signal<PackageItem[]>([]);
  protected readonly printMode = signal<'voucher' | 'detail'>('voucher');
  protected readonly detailTab = signal<'info' | 'receive'>('info');

  protected readonly labelViews = computed(() => {
    const d = this.selected();
    if (!d) {
      return [];
    }
    return buildPackageLabelViews(
      this.packages(),
      d.lines,
      d.warehouseCode,
      d.binCode,
      d.approvalStatus === 'Sent' ||
        d.approvalStatus === 'PartiallyReceived' ||
        d.approvalStatus === 'Completed'
        ? d.requestNumber
        : null,
    );
  });
  protected readonly receiveLines = signal<Record<number, ReceiveLineInput>>({});
  protected readonly receiveNotes = signal('');

  /* E36: nút theo đúng mã quyền mà endpoint backend đòi, không theo tên role.

     Danh sách role gắn cứng và bảng phân quyền trong database trôi khỏi nhau
     ngay lần đầu Admin sửa một role: nút hiện mà bấm vào 403, hoặc nút ẩn với
     người thật sự có quyền. */
  protected readonly canCreate = computed(() =>
    this.auth.hasPermission('InboundRequests.Create'),
  );

  protected readonly canSend = computed(() => this.auth.hasPermission('InboundRequests.Create'));

  protected readonly canReceive = computed(() =>
    this.auth.hasPermission('InboundRequests.Operate'),
  );

  protected readonly showOnlyMineToggle = computed(() =>
    this.auth.hasAnyRole([
      RoleCodes.Admin,
      RoleCodes.Leader,
      RoleCodes.Gps,
      RoleCodes.Accounting,
      RoleCodes.Pm,
      RoleCodes.WarehouseStaff,
    ]),
  );

  protected readonly totalPages = computed(() => Math.max(1, Math.ceil(this.totalCount() / this.pageSize())));

  protected readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    const cur = this.page();
    const start = Math.max(1, cur - 2);
    const end = Math.min(total, start + 4);
    const list: number[] = [];
    for (let p = Math.max(1, end - 4); p <= end; p++) list.push(p);
    return list;
  });

  protected readonly rangeLabel = computed(() => {
    const total = this.totalCount();
    if (total === 0) return 'Showing 0 of 0 records';
    const start = (this.page() - 1) * this.pageSize() + 1;
    const end = Math.min(total, start + this.rows().length - 1);
    return `Showing ${start}–${end} of ${total} records`;
  });

  protected readonly detailTimeline = computed<InboundTimelineEntry[]>(() => {
    const d = this.selected();
    if (!d) return [];
    const entries: InboundTimelineEntry[] = [];

    if (d.approvalStatus === 'Cancelled') {
      entries.push({
        title: 'Cancelled',
        at: d.completedAt || d.createdAt,
        by: d.requesterFullName || 'System',
        tone: 'red',
        comment: d.closingReason,
      });
    }

    if (d.receivingStatus === 'Completed' && d.completedAt) {
      entries.push({
        title: 'Fully Received (Completed)',
        at: d.completedAt,
        by: d.receivedByFullName || 'Warehouse Staff',
        tone: 'green',
      });
    } else if (d.receivingStatus === 'PartiallyReceived' || d.approvalStatus === 'PartiallyReceived') {
      entries.push({
        title: 'Partially Received',
        at: d.sentAt || d.createdAt,
        by: d.receivedByFullName || 'Warehouse Staff',
        tone: 'blue',
        comment: `Received ${d.totalReceivedQuantity ?? 0} / ${d.totalQuantity} — open for subsequent deliveries`,
      });
    }

    if (d.sentAt) {
      entries.push({
        title: 'Sent to Supplier & QR Generated',
        at: d.sentAt,
        by: d.sentByFullName || d.requesterFullName || 'System',
        tone: 'green',
        comment: d.supplierEmail ? `Queued email with QR labels to ${d.supplierEmail}` : null,
      });
    }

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
        by: d.requesterFullName || 'Requester',
        tone: 'blue',
      });
    }

    entries.push({
      title: 'Requested',
      at: d.createdAt,
      by: d.requesterFullName || 'Requester',
      tone: 'ring',
    });

    return entries;
  });


  constructor() {
    this.catalog.searchSuppliers({ page: 1, pageSize: 200, isActive: true, sortBy: 'name', sortDir: 'asc' }).subscribe({
      next: (res) => this.suppliers.set(res.items),
    });

    // Mở thẳng một phiếu từ nơi khác (quét QR IN- ở màn nhận hàng): lọc đúng
    // mã rồi để load() tự chọn dòng duy nhất còn lại.
    const scanned = (this.route.snapshot.queryParamMap.get('request') ?? '').trim();

    if (scanned) {
      this.fRequestNumber.set(scanned);
      this.statusFilter.set(null);
    }

    this.load();
  }

  protected badgeLabel(status: InboundWorkflowStatus): string {
    switch (status) {
      case 'Draft': return 'Requested';
      case 'Submitted': return 'Submitted';
      case 'Sent': return 'Sent';
      case 'PartiallyReceived': return 'Partially Received';
      case 'Completed': return 'Completed';
      case 'Cancelled': return 'Cancelled';
      case 'CancelRequested': return 'Cancelling';
    }
  }

  protected badgeClass(status: InboundWorkflowStatus): string {
    switch (status) {
      case 'Completed': return 'st-received';
      case 'PartiallyReceived': return 'st-gps';
      case 'Sent': return 'st-approved';
      case 'CancelRequested':
      case 'Submitted': return 'st-submit';
      case 'Cancelled': return 'st-gps-cancel';
      default: return 'st-draft';
    }
  }

  protected rowIndex(i: number): number {
    return (this.page() - 1) * this.pageSize() + i + 1;
  }

  protected lineRemaining(l: InboundRequestLine): number {
    return Math.max(0, l.requestedQuantity - l.receivedQuantity - (l.rejectedQuantity ?? 0) - (l.damagedQuantity ?? 0));
  }

  protected canReceiveNow(d: InboundRequestDetail): boolean {
    return (
      this.canReceive() &&
      d.receivingStatus !== 'Completed' &&
      (d.approvalStatus === 'Sent' || d.approvalStatus === 'PartiallyReceived')
    );
  }

  protected hasQrPackages(d: InboundRequestDetail): boolean {
    return (
      d.approvalStatus === 'Sent' ||
      d.approvalStatus === 'PartiallyReceived' ||
      d.approvalStatus === 'Completed' ||
      d.receivingStatus === 'Completed' ||
      this.packages().length > 0
    );
  }




  /** Chỉ gọi API khi bấm Search / Enter; mọi ô lọc chỉ ghi vào signal. */
  protected applyFilters(): void {
    this.page.set(1);
    this.load();
  }

  protected resetFilters(): void {
    this.fRequestNumber.set('');
    this.fMaterial.set('');
    this.fPoNumber.set('');
    this.fCreatedBy.set('');
    this.supplierId.set(null);
    this.statusFilter.set(null);
    this.fromDate.set('');
    this.toDate.set('');
    this.onlyMine.set(false);
    this.page.set(1);
    this.load();
  }

  protected goPage(p: number): void {
    if (p < 1 || p > this.totalPages() || p === this.page()) return;
    this.page.set(p);
    this.load();
  }

  /**
   * Số dòng mỗi trang do chiều cao khung bảng quyết định, thay cho ô "Rows/page"
   * trước đây: chọn tay thì số dòng không khớp khung và bảng lại cuộn dọc.
   */
  protected onAutoRows(rows: number): void {
    if (this.pageSize() === rows) {
      return;
    }
    this.pageSize.set(rows);
    this.page.set(1);
    this.load();
  }

  protected load(selectId?: number): void {
    this.loading.set(true);
    this.service
      .search({
        page: this.page(),
        pageSize: this.pageSize(),
        approvalStatus: this.statusFilter(),
        supplierId: this.supplierId(),
        fromDate: this.fromDate() || null,
        toDate: this.toDate() || null,
        requesterUserId: this.onlyMine() ? (this.auth.user()?.id ?? null) : null,
        requestNumber: this.fRequestNumber().trim() || null,
        material: this.fMaterial().trim() || null,
        poNumber: this.fPoNumber().trim() || null,
        createdBy: this.fCreatedBy().trim() || null,
      })
      .subscribe({
        next: (res) => {
          this.rows.set(res.items);
          this.totalCount.set(res.totalCount);
          this.loading.set(false);
          // D29: phiếu đang mở mà không còn trong kết quả mới thì khung chi
          // tiết phải đi theo danh sách. Để nguyên thì người dùng lọc sang
          // trạng thái khác vẫn thấy phiếu cũ, bấm nút trên đó và được một
          // lỗi khó hiểu.
          const wanted  = selectId ?? this.selected()?.id;
          const inPage  = wanted !== undefined && res.items.some((r) => r.id === wanted);
          const targetId = inPage ? wanted : res.items[0]?.id;

          if (targetId) {
            this.selectById(targetId);
          } else {
            this.pendingDetailId = null;
            this.selected.set(null);
            this.packages.set([]);
          }
        },
        error: (err: unknown) => {
          this.loading.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected openCreateDialog(): void {
    this.dialog
      .open(InboundCreateDialog, {
        width: '1120px',
        maxWidth: '96vw',
        panelClass: 'inbound-create-panel',
        disableClose: true,
      })
      .afterClosed()
      .subscribe((created) => {
        if (created) {
          this.page.set(1);
          this.load(created.id);
        }
      });
  }

  protected selectRow(row: InboundRequestListItem): void {
    this.selectById(row.id);
  }

  /**
   * D29: id đang được chờ chi tiết. Bấm nhanh qua ba dòng thì ba lời gọi cùng
   * bay đi, và cái về sau cùng chưa chắc là cái được bấm sau cùng — không có
   * mốc này thì khung chi tiết dừng ở một phiếu người dùng không chọn.
   */
  private pendingDetailId: number | null = null;

  protected selectById(id: number): void {
    this.pendingDetailId = id;
    this.loadingDetail.set(true);
    this.service.get(id).subscribe({
      next: (detail) => {
        if (this.pendingDetailId !== id) {
          return;
        }

        this.selected.set(detail);
        this.detailTab.set('info');
        this.initReceiveInputs(detail);
        this.loadingDetail.set(false);
        if (detail.approvalStatus === 'CancelRequested') {
          this.reloadWhen(id, (d) => d.approvalStatus !== 'CancelRequested');
        }
        if (this.hasQrPackages(detail)) {
          this.service.getPackages(id).subscribe({
            next: (pkgs) => {
              if (this.pendingDetailId === id) {
                this.packages.set(pkgs);
              }
            },
            error: () => {
              if (this.pendingDetailId === id) {
                this.packages.set([]);
              }
            },
          });
        } else {
          this.packages.set([]);
        }
      },
      error: (err: unknown) => {
        this.loadingDetail.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  protected closeDetail(): void {
    this.selected.set(null);
    this.packages.set([]);
  }

  protected isOwnerOrManager(d: InboundRequestDetail): boolean {
    return (
      d.requesterUserId === this.auth.user()?.id ||
      // Điều kiện theo dữ liệu (người tạo) giữ nguyên; phần "người quản lý"
      // hỏi quyền thay vì tên role (E36).
      this.auth.hasPermission('InboundRequests.Operate')
    );
  }

  protected canSubmit(d: InboundRequestDetail): boolean {
    return d.approvalStatus === 'Draft' && this.isOwnerOrManager(d);
  }

  protected canSendToSupplier(d: InboundRequestDetail): boolean {
    return d.approvalStatus === 'Submitted' && this.canSend();
  }

  protected canCancel(d: InboundRequestDetail): boolean {
    return (
      (d.approvalStatus === 'Draft' ||
        d.approvalStatus === 'Submitted' ||
        d.approvalStatus === 'Sent' ||
        d.approvalStatus === 'PartiallyReceived') &&
      this.isOwnerOrManager(d)
    );
  }

  protected submit(d: InboundRequestDetail): void {
    this.runAction(this.service.submit(d.id), `Submitted request ${d.requestNumber}.`);
  }

  protected sendToSupplier(d: InboundRequestDetail): void {
    this.working.set(true);
    this.service.send(d.id).subscribe({
      next: (updated) => {
        this.working.set(false);
        this.selected.set(updated);
        this.notifications.success(
          `Sent request ${updated.requestNumber} to supplier, generated Expected QR labels, and queued email.`,
        );
        this.service.getPackages(updated.id).subscribe({ next: (p) => this.packages.set(p) });
        this.load(updated.id);
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  protected cancelReq(d: InboundRequestDetail): void {
    const label =
      d.approvalStatus === 'PartiallyReceived'
        ? 'Enter reason for cancelling remaining items (received history will be kept):'
        : 'Cancellation reason (optional):';
    const reason = window.prompt(label);
    if (reason === null) return;
    this.runAction(this.service.cancel(d.id, reason.trim() || null), `Cancelled request ${d.requestNumber}.`);
  }

  protected openReceiveMode(d: InboundRequestDetail): void {
    this.initReceiveInputs(d);
    this.detailTab.set('receive');
  }

  protected updateReceiveLine(detailId: number, patch: Partial<ReceiveLineInput>): void {
    this.receiveLines.update((map) => ({
      ...map,
      [detailId]: { ...map[detailId], ...patch },
    }));
  }

  /**
   * Chốt đợt nhận. `closeShort` đóng hẳn phiếu dù hàng chưa về đủ — phần hụt
   * ghi thành sai lệch, nên đòi mỗi dòng còn thiếu phải có lý do.
   */
  protected confirmReceive(d: InboundRequestDetail, closeShort = false): void {
    const open = d.lines.filter((l) => this.lineRemaining(l) > 0);

    const lines = open.map((l) => {
      const inp = this.receiveLines()[l.id];
      return {
        detailId: l.id,
        receivedQuantity: Number(inp?.receivedQuantity ?? 0),
        rejectedQuantity: Number(inp?.rejectedQuantity ?? 0),
        damagedQuantity: Number(inp?.damagedQuantity ?? 0),
        discrepancyReason: inp?.discrepancyReason?.trim() || null,
        shortageReasonId: inp?.shortageReasonId ?? l.shortageReasonId ?? null,
      };
    });

    if (closeShort) {
      const missing = open
        .filter((l, index) => {
          const line = lines[index];
          const batch = line.receivedQuantity + line.rejectedQuantity + line.damagedQuantity;

          return batch < this.lineRemaining(l) && !line.shortageReasonId;
        })
        .map((l) => l.materialCode);

      if (missing.length > 0) {
        this.notifications.error(
          `Choose a shortage reason for ${missing.join(', ')} before closing this request short.`,
        );
        return;
      }

      if (!window.confirm(
        `Close request ${d.requestNumber} with what has arrived? The gap is recorded as a ` +
        `receiving discrepancy and no further deliveries are expected.`,
      )) {
        return;
      }
    }

    this.working.set(true);
    this.service
      .confirmReceive(d.id, {
        receiptDate: null,
        binId: null,
        notes: this.receiveNotes().trim() || null,
        lines,
        closeShort,
      })
      .subscribe({
        next: (updated) => {
          this.working.set(false);
          this.selected.set(updated);
          this.detailTab.set('info');
          const msg =
            updated.approvalStatus === 'Completed' || updated.receivingStatus === 'Completed'
              ? `Completed 100% receiving for request ${updated.requestNumber}.`
              : `Recorded partial receiving for request ${updated.requestNumber} — open for next deliveries.`;
          this.notifications.success(msg);
          this.service.getPackages(updated.id).subscribe({ next: (p) => this.packages.set(p) });
          // Kho trả lời ngay, còn danh sách đọc từ Procurement và trễ một nhịp. Tải lại
          // liền thì phiếu vừa nhận xong hiện lại như chưa nhận.
          this.reloadWhen(updated.id, (d) =>
            d.lines.every((line) => {
              const received = updated.lines.find((l) => l.id === line.id);
              return (
                !received ||
                (line.receivedQuantity >= received.receivedQuantity &&
                  (line.rejectedQuantity ?? 0) >= (received.rejectedQuantity ?? 0) &&
                  (line.damagedQuantity ?? 0) >= (received.damagedQuantity ?? 0))
              );
            }) && (updated.receivingStatus !== 'Completed' || d.receivingStatus === 'Completed'),
          );
        },
        error: (err: unknown) => {
          this.working.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected expectedQrCount(packingRequired: boolean, masterSize: number, qty: number): string {
    if (!packingRequired || masterSize <= 0) return 'Loose item';
    if (qty <= 0) return '0 QR';
    return `${Math.ceil(qty / masterSize)} pkg(s) (×${masterSize})`;
  }

  /** Thời điểm in, in ở chân phiếu. */
  protected printedAt = new Date();

  /** In phiếu nhập tổng hợp (không gồm trang tem kiện). */
  protected printVoucher(): void {
    this.printMode.set('voucher');
    this.printedAt = new Date();
    void waitForPrintImages().then(() => window.print());
  }

  /** In riêng bộ tem QR chi tiết từng kiện hàng (đầy đủ Part, Size/Qty, Phiếu nhập, NCC, Kho/Bin). */
  protected printDetail(): void {
    this.printMode.set('detail');
    this.printedAt = new Date();
    void waitForPrintImages().then(() => window.print());
  }

  protected exportDetailCsv(d: InboundRequestDetail): void {
    const header = [
      'No',
      'MaterialCode',
      'MaterialName',
      'UOM',
      'Warehouse',
      'Location',
      'RequestedQty',
      'ReceivedQty',
      'DefectiveRejectedQty',
      'UnitCost',
      'LineAmount',
      'FifoLot',
    ];
    const rows = d.lines.map((l, idx) => [
      idx + 1,
      l.materialCode,
      `"${(l.materialName ?? '').replace(/"/g, '""')}"`,
      l.uomCode,
      l.warehouseCode ?? d.warehouseCode,
      l.binCode ?? '',
      l.requestedQuantity,
      l.receivedQuantity,
      (l.rejectedQuantity ?? 0) + (l.damagedQuantity ?? 0),
      l.unitCost,
      l.lineAmount,
      l.lotNumber ?? '',
    ]);
    const csv = '\uFEFF' + [header.join(','), ...rows.map((r) => r.join(','))].join('\r\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `${d.requestNumber}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }

  private initReceiveInputs(d: InboundRequestDetail): void {
    const map: Record<number, ReceiveLineInput> = {};
    for (const l of d.lines) {
      map[l.id] = {
        detailId: l.id,
        receivedQuantity: this.lineRemaining(l),
        rejectedQuantity: 0,
        damagedQuantity: 0,
        discrepancyReason: '',
        shortageReasonId: l.shortageReasonId ?? null,
      };
    }
    this.receiveLines.set(map);
    this.receiveNotes.set('');
  }

  private following?: Subscription;

  /** Chờ phiếu cập nhật xong rồi tải lại, trừ khi người dùng đã chuyển sang phiếu khác. */
  private reloadWhen(id: number, settled: (d: InboundRequestDetail) => boolean): void {
    this.following?.unsubscribe();
    this.following = waitUntil(() => this.service.get(id), settled)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.load(this.selected()?.id));
  }

  private runAction(obs$: import('rxjs').Observable<InboundRequestDetail>, successMsg: string): void {
    this.working.set(true);
    obs$.subscribe({
      next: (updated) => {
        this.working.set(false);
        this.selected.set(updated);
        this.notifications.success(successMsg);
        this.load(updated.id);
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }
}
