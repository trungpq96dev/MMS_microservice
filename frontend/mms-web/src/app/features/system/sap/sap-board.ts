import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTabsModule } from '@angular/material/tabs';
import { MatTooltipModule } from '@angular/material/tooltip';
import { AuthService } from '../../../core/auth/auth.service';
import { RoleCodes } from '../../../core/models/auth.models';
import { BudgetPeriod, Department } from '../../../core/models/master-data.models';
import {
  AccountingAdjustment,
  AdjustmentType,
  FiscalPeriod,
  FiscalPeriodHistory,
  ReconciliationResultType,
  ReconciliationRow,
  ReconciliationSummary,
  SapImportBatch,
  SapImportDetail,
} from '../../../core/models/sap.models';
import { toApiError } from '../../../core/services/api-error';
import { BudgetsService } from '../../../core/services/budgets.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { SapService } from '../../../core/services/sap.service';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

/** Bộ lọc của tab Đối chiếu; `all` là không lọc. */
type ResultFilter = ReconciliationResultType | 'all' | 'blocking';

@Component({
  selector: 'app-sap-board',
  imports: [
    MatPaginatorModule,
    AutoRowsDirective,
    FormsModule,
    DecimalPipe,
    DatePipe,
    MatCardModule,
    MatTabsModule,
    MatTableModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule,
    MatChipsModule,
    MatProgressBarModule,
    MatTooltipModule,
  ],
  templateUrl: './sap-board.html',
  styleUrl: './sap.scss',
})
export class SapBoardPage {
  private readonly sap = inject(SapService);
  private readonly organization = inject(OrganizationService);
  private readonly budgets = inject(BudgetsService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);

  // --- trạng thái chung ---

  readonly loading = signal(false);
  readonly periods = signal<FiscalPeriod[]>([]);
  readonly periodHistories = signal<FiscalPeriodHistory[]>([]);
  readonly batches = signal<SapImportBatch[]>([]);
  readonly selectedPeriodId = signal<number | null>(null);
  readonly selectedBatchId = signal<number | null>(null);

  readonly summary = signal<ReconciliationSummary | null>(null);
  readonly invalidRows = signal<SapImportDetail[]>([]);
  readonly adjustments = signal<AccountingAdjustment[]>([]);
  readonly departments = signal<Department[]>([]);
  readonly budgetPeriod = signal<BudgetPeriod | null>(null);

  // --- form nạp file ---

  readonly pendingFile = signal<File | null>(null);
  readonly importNotes = signal('');

  // --- form điều chỉnh ---

  readonly adjustRow = signal<ReconciliationRow | null>(null);
  readonly adjustType = signal<AdjustmentType>('BudgetTopUp');
  readonly adjustDepartmentId = signal<number | null>(null);
  readonly adjustAmount = signal<number | null>(null);
  readonly adjustReason = signal('');

  // --- form kỳ mới ---

  readonly newPeriodYear = signal(new Date().getFullYear());
  readonly newPeriodMonth = signal(new Date().getMonth() + 1);
  readonly closeNote = signal('');
  readonly reopenReason = signal('');

  readonly resultFilter = signal<ResultFilter>('all');

  readonly canWrite = computed(() =>
    this.auth.hasAnyRole([RoleCodes.Admin, RoleCodes.Accounting]),
  );

  readonly selectedPeriod = computed(() =>
    this.periods().find((p) => p.id === this.selectedPeriodId()) ?? null,
  );

  // ----------------------------------------------------------- phân trang --
  // Mỗi tab tự cắt trang theo chiều cao còn lại, nhờ vậy trang không cuộn dọc.
  readonly batchPageIndex = signal(0);
  readonly batchPageSize = signal(5);
  readonly pagedBatches = computed(() => {
    const size = this.batchPageSize();
    const start = this.batchPageIndex() * size;
    return this.batches().slice(start, start + size);
  });

  readonly rowPageIndex = signal(0);
  readonly rowPageSize = signal(8);

  readonly adjustPageIndex = signal(0);
  readonly adjustPageSize = signal(5);
  readonly pagedAdjustments = computed(() => {
    const size = this.adjustPageSize();
    const start = this.adjustPageIndex() * size;
    return this.adjustments().slice(start, start + size);
  });

  onBatchPage(event: PageEvent): void {
    this.batchPageIndex.set(event.pageIndex);
  }

  onBatchAutoRows(rows: number): void {
    this.batchPageSize.set(rows);
    this.batchPageIndex.set(
      Math.min(this.batchPageIndex(), Math.max(0, Math.ceil(this.batches().length / rows) - 1)),
    );
  }

  onRowPage(event: PageEvent): void {
    this.rowPageIndex.set(event.pageIndex);
  }

  onRowAutoRows(rows: number): void {
    this.rowPageSize.set(rows);
    this.rowPageIndex.set(
      Math.min(this.rowPageIndex(), Math.max(0, Math.ceil(this.visibleRows().length / rows) - 1)),
    );
  }

  onAdjustPage(event: PageEvent): void {
    this.adjustPageIndex.set(event.pageIndex);
  }

  onAdjustAutoRows(rows: number): void {
    this.adjustPageSize.set(rows);
    this.adjustPageIndex.set(
      Math.min(this.adjustPageIndex(), Math.max(0, Math.ceil(this.adjustments().length / rows) - 1)),
    );
  }

  readonly selectedBatch = computed(() =>
    this.batches().find((b) => b.id === this.selectedBatchId()) ?? null,
  );

  readonly batchColumns = [
    'batchNumber',
    'fileName',
    'rows',
    'status',
    'run',
    'importedAt',
    'actions',
  ];

  readonly rowColumns = [
    'materialCode',
    'mmsQuantity',
    'sapQuantity',
    'quantityDifference',
    'mmsAmount',
    'sapAmount',
    'amountDifference',
    'resultType',
    'actions',
  ];

  readonly invalidColumns = ['rowNumber', 'materialCode', 'errorMessage', 'rawLine'];

  readonly adjustmentColumns = [
    'adjustmentNumber',
    'materialCode',
    'adjustmentType',
    'amount',
    'reason',
    'createdBy',
  ];

  readonly resultFilters: { value: ResultFilter; label: string }[] = [
    { value: 'all', label: 'All' },
    { value: 'blocking', label: 'Blocking Close' },
    { value: 'Matched', label: 'Matched' },
    { value: 'QuantityMismatch', label: 'Qty Mismatch' },
    { value: 'PriceDifference', label: 'Price Diff' },
    { value: 'BudgetDifference', label: 'Budget Diff' },
    { value: 'MissingInSap', label: 'Missing in SAP' },
    { value: 'MissingInMms', label: 'Missing in MMS' },
  ];

  readonly adjustmentTypes: { value: AdjustmentType; label: string }[] = [
    { value: 'BudgetTopUp', label: 'Budget Top-Up' },
    { value: 'PriceCorrection', label: 'Price Correction' },
    { value: 'QuantityNote', label: 'Quantity Discrepancy Note' },
  ];

  /** Dòng đang hiện ở tab Đối chiếu, sau khi lọc. */
  readonly pagedVisibleRows = computed(() => {
    const size = this.rowPageSize();
    const start = this.rowPageIndex() * size;
    return this.visibleRows().slice(start, start + size);
  });

  readonly visibleRows = computed(() => {
    const rows = this.summary()?.rows ?? [];
    const filter = this.resultFilter();

    if (filter === 'all') {
      return rows;
    }

    if (filter === 'blocking') {
      return rows.filter((r) => this.isBlocking(r));
    }

    return rows.filter((r) => r.resultType === filter);
  });

  constructor() {
    this.loadPeriods();
    this.organization.searchDepartments({ page: 1, pageSize: 200 }).subscribe({
      next: (result) => this.departments.set(result.items),
      error: () => this.departments.set([]),
    });

    // Cấp thêm ngân sách phải rót vào một kỳ ngân sách cụ thể; lấy kỳ đang mở
    // một lần ở đây thay vì hỏi lại mỗi lần bấm điều chỉnh.
    this.budgets.getCurrentPeriod().subscribe({
      next: (period) => this.budgetPeriod.set(period),
      error: () => this.budgetPeriod.set(null),
    });
  }

  // ------------------------------------------------------------ kỳ kế toán --

  private loadPeriods(): void {
    this.loading.set(true);

    this.sap.getPeriods().subscribe({
      next: (periods) => {
        this.periods.set(periods);

        if (this.selectedPeriodId() === null) {
          // Kỳ chứa hôm nay, không phải kỳ mở mới nhất: kế toán có thể đã mở
          // sẵn vài kỳ tới, và mở màn hình ra mà thấy tháng sau thì mọi con số
          // đều rỗng, trông như hệ thống mất dữ liệu.
          const today = new Date().toISOString().slice(0, 10);

          const current = periods.find(
            (p) => p.startDate.slice(0, 10) <= today && today <= p.endDate.slice(0, 10),
          );

          this.selectedPeriodId.set(
            current?.id ?? periods.find((p) => p.status === 'Open')?.id ?? periods[0]?.id ?? null,
          );
        }

        this.loadBatches();
        this.loading.set(false);
      },
      error: (error) => {
        this.notifications.error(toApiError(error).message);
        this.loading.set(false);
      },
    });
  }

  onPeriodChange(periodId: number | null): void {
    this.selectedPeriodId.set(periodId);
    this.selectedBatchId.set(null);
    this.summary.set(null);
    this.invalidRows.set([]);
    this.adjustments.set([]);
    this.loadBatches();
    this.loadPeriodHistories();
  }

  loadPeriodHistories(): void {
    this.sap.getPeriodHistories(this.selectedPeriodId()).subscribe({
      next: (rows) => this.periodHistories.set(rows),
      error: () => this.periodHistories.set([]),
    });
  }

  createPeriod(): void {
    this.loading.set(true);

    this.sap
      .createPeriod({ year: this.newPeriodYear(), month: this.newPeriodMonth() })
      .subscribe({
        next: (period) => {
          this.notifications.success(`Opened period ${period.periodCode}.`);
          this.selectedPeriodId.set(period.id);
          this.loadPeriods();
        },
        error: (error) => {
          this.notifications.error(toApiError(error).message);
          this.loading.set(false);
        },
      });
  }

  closePeriod(): void {
    const period = this.selectedPeriod();

    if (!period) {
      return;
    }

    this.loading.set(true);

    this.sap.closePeriod(period.id, this.closeNote().trim() || null).subscribe({
      next: (closed) => {
        this.notifications.success(`Closed period ${closed.periodCode}.`);
        this.closeNote.set('');
        this.loadPeriods();
        this.loadPeriodHistories();
      },
      error: (error) => {
        this.notifications.error(toApiError(error).message);
        this.loading.set(false);
      },
    });
  }

  reopenPeriod(): void {
    const period = this.selectedPeriod();
    const reason = this.reopenReason().trim();

    if (!period) {
      return;
    }

    if (!reason) {
      this.notifications.error('A reason is required to reopen a closed fiscal period.');
      return;
    }

    this.loading.set(true);

    this.sap.reopenPeriod(period.id, reason).subscribe({
      next: (opened) => {
        this.notifications.success(`Reopened period ${opened.periodCode}.`);
        this.reopenReason.set('');
        this.loadPeriods();
        this.loadPeriodHistories();
      },
      error: (error) => {
        this.notifications.error(toApiError(error).message);
        this.loading.set(false);
      },
    });
  }

  // ---------------------------------------------------------------- nạp file --

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.pendingFile.set(input.files?.[0] ?? null);
  }

  importFile(): void {
    const file = this.pendingFile();
    const period = this.selectedPeriod();

    if (!file || !period) {
      return;
    }

    this.loading.set(true);

    this.sap.import(file, period.periodCode, this.importNotes().trim() || null).subscribe({
      next: (result) => {
        this.pendingFile.set(null);
        this.importNotes.set('');

        if (result.batch.errorRows > 0) {
          this.notifications.warning(
            `${result.batch.batchNumber}: ${result.batch.validRows}/${result.batch.totalRows} valid rows, `
              + `${result.batch.errorRows} rejected.`,
          );
        } else {
          this.notifications.success(
            `${result.batch.batchNumber}: imported ${result.batch.validRows} rows with no errors.`,
          );
        }

        this.selectedBatchId.set(result.batch.id);
        this.invalidRows.set(result.invalidRows);
        this.summary.set(null);
        this.loadBatches();
      },
      error: (error) => {
        this.notifications.error(toApiError(error).message);
        this.loading.set(false);
      },
    });
  }

  private loadBatches(): void {
    const periodId = this.selectedPeriodId();

    if (periodId === null) {
      this.batches.set([]);
      this.loading.set(false);
      return;
    }

    this.sap.searchBatches({ page: 1, pageSize: 50, fiscalPeriodId: periodId }).subscribe({
      next: (result) => {
        this.batches.set(result.items);

        const selected = this.selectedBatchId();

        if (selected !== null && result.items.some((b) => b.id === selected)) {
          this.loadBatchDetail(selected);
        }

        // Mọi đường vào màn hình đều kết thúc ở đây, nên cờ chờ cũng tắt ở
        // đây. Để từng chỗ gọi tự tắt thì chỉ cần quên một chỗ là nút bấm
        // kẹt vĩnh viễn — và người dùng không có cách nào gỡ ngoài tải lại trang.
        this.loading.set(false);
      },
      error: (error) => {
        this.notifications.error(toApiError(error).message);
        this.loading.set(false);
      },
    });
  }

  selectBatch(batch: SapImportBatch): void {
    this.selectedBatchId.set(batch.id);
    this.loadBatchDetail(batch.id);
  }

  private loadBatchDetail(batchId: number): void {
    this.sap.getRows(batchId, true).subscribe({
      next: (rows) => this.invalidRows.set(rows),
      error: () => this.invalidRows.set([]),
    });

    this.sap.getAdjustments(batchId).subscribe({
      next: (rows) => this.adjustments.set(rows),
      error: () => this.adjustments.set([]),
    });

    const batch = this.batches().find((b) => b.id === batchId);

    if (batch && batch.lastRunNumber > 0) {
      this.sap.getReconciliation(batchId).subscribe({
        next: (summary) => this.summary.set(summary),
        error: () => this.summary.set(null),
      });
    } else {
      this.summary.set(null);
    }
  }

  // ---------------------------------------------------------------- đối chiếu --

  reconcile(): void {
    const batchId = this.selectedBatchId();

    if (batchId === null) {
      return;
    }

    this.loading.set(true);

    this.sap.reconcile(batchId).subscribe({
      next: (summary) => {
        this.summary.set(summary);
        this.notifications.success(
          `Run ${summary.runNumber}: ${summary.matchedCount}/${summary.totalMaterials} materials matched, `
            + `${summary.blockingCount} blocking period close.`,
        );
        this.loadBatches();
        this.loading.set(false);
      },
      error: (error) => {
        this.notifications.error(toApiError(error).message);
        this.loading.set(false);
      },
    });
  }

  /** Dòng còn chặn đóng kỳ: lệch vượt ngưỡng và chưa ai xử. */
  isBlocking(row: ReconciliationRow): boolean {
    return row.resultType !== 'Matched' && !row.withinTolerance && !row.isResolved;
  }

  rowClass(row: ReconciliationRow): string {
    if (row.resultType === 'Matched') {
      return 'row--matched';
    }

    return this.isBlocking(row) ? 'row--blocking' : 'row--resolved';
  }

  // --------------------------------------------------------------- điều chỉnh --

  startAdjust(row: ReconciliationRow): void {
    this.adjustRow.set(row);
    this.adjustReason.set('');
    this.adjustDepartmentId.set(null);

    // Gợi ý sẵn thứ hợp lý nhất cho từng loại lệch; người bấm vẫn đổi được.
    if (row.resultType === 'BudgetDifference') {
      this.adjustType.set('BudgetTopUp');
      this.adjustAmount.set(Math.abs(row.amountDifference));
    } else if (row.resultType === 'QuantityMismatch') {
      this.adjustType.set('QuantityNote');
      this.adjustAmount.set(null);
    } else {
      this.adjustType.set('PriceCorrection');
      this.adjustAmount.set(null);
    }
  }

  cancelAdjust(): void {
    this.adjustRow.set(null);
  }

  submitAdjust(): void {
    const batchId = this.selectedBatchId();
    const row = this.adjustRow();

    if (batchId === null || !row) {
      return;
    }

    this.loading.set(true);

    this.sap
      .createAdjustment(batchId, {
        materialId: row.materialId,
        adjustmentType: this.adjustType(),
        departmentId: this.adjustType() === 'BudgetTopUp' ? this.adjustDepartmentId() : null,
        budgetPeriodId:
          this.adjustType() === 'BudgetTopUp' ? (this.budgetPeriod()?.id ?? null) : null,
        amount: this.adjustType() === 'BudgetTopUp' ? this.adjustAmount() : null,
        reason: this.adjustReason().trim(),
      })
      .subscribe({
        next: (adjustment) => {
          this.notifications.success(
            `Recorded adjustment ${adjustment.adjustmentNumber} for ${adjustment.materialCode}.`,
          );
          this.adjustRow.set(null);
          this.loadBatchDetail(batchId);
          this.loading.set(false);
        },
        error: (error) => {
          this.notifications.error(toApiError(error).message);
          this.loading.set(false);
        },
      });
  }

  // --------------------------------------------------------------- xuất file --

  exportFile(): void {
    const batch = this.selectedBatch();

    if (!batch) {
      return;
    }

    this.sap.export(batch.id).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');

        link.href = url;
        link.download = `${batch.batchNumber}-export.csv`;
        link.click();

        URL.revokeObjectURL(url);
      },
      error: (error) => this.notifications.error(toApiError(error).message),
    });
  }
}
