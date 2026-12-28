import { DatePipe, DecimalPipe, formatDate } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { forkJoin, Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { RoleCodes } from '../../../core/models/auth.models';
import {
  BudgetReconciliation,
  BudgetTransaction,
  BudgetTransactionLabels,
  DepartmentBudget,
} from '../../../core/models/budget.models';
import { BudgetPeriod, Department } from '../../../core/models/master-data.models';
import { PagedResult } from '../../../core/models/paging.models';
import { toApiError } from '../../../core/services/api-error';
import { BudgetsService } from '../../../core/services/budgets.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import {
  AllocateBudgetDialog,
  AllocateBudgetDialogData,
  AllocateBudgetDialogResult,
} from './allocate-budget-dialog';
import { AdjustBudgetDialog, AdjustBudgetDialogResult } from './adjust-budget-dialog';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { AutoRowsDirective } from '../../../shared/auto-rows.directive';

@Component({
  selector: 'app-budget-list',
  imports: [
    MatPaginatorModule,
    AutoRowsDirective,
    FormsModule,
    DecimalPipe,
    DatePipe,
    MatCardModule,
    MatTableModule,
    MatFormFieldModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressBarModule,
  ],
  templateUrl: './budget-list.html',
  styleUrl: './budget-list.scss',
})
export class BudgetListPage {
  private readonly budgets = inject(BudgetsService);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly dialog = inject(MatDialog);

  readonly loading = signal(true);
  readonly periods = signal<BudgetPeriod[]>([]);
  readonly periodId = signal<number | null>(null);
  readonly rows = signal<DepartmentBudget[]>([]);
  readonly reconciliation = signal<BudgetReconciliation[]>([]);

  readonly selected = signal<DepartmentBudget | null>(null);
  readonly transactions = signal<BudgetTransaction[]>([]);
  readonly loadingTransactions = signal(false);

  // ----------------------------------------------------------- phân trang --
  // Hai danh sách, mỗi bên tự cắt trang theo chiều cao cột của nó.
  readonly pageIndex = signal(0);
  readonly pageSize = signal(4);
  readonly pagedRows = computed(() => {
    const size = this.pageSize();
    const start = this.pageIndex() * size;
    return this.rows().slice(start, start + size);
  });

  readonly txnPageIndex = signal(0);
  readonly txnPageSize = signal(8);
  readonly pagedTransactions = computed(() => {
    const size = this.txnPageSize();
    const start = this.txnPageIndex() * size;
    return this.transactions().slice(start, start + size);
  });

  readonly transactionColumns = ['createdAt', 'transactionType', 'reference', 'amount', 'balanceAfter', 'createdBy'];

  readonly canAdjust = computed(() =>
    this.auth.hasAnyRole([RoleCodes.Admin, RoleCodes.Accounting]),
  );

  readonly selectedPeriod = computed(() => this.periods().find((p) => p.id === this.periodId()) ?? null);

  readonly isDepartmentScoped = computed(
    () => !this.auth.hasAnyRole([RoleCodes.Admin, RoleCodes.Accounting, RoleCodes.Pm, RoleCodes.Gps]),
  );

  readonly departmentName = computed(() => this.auth.user()?.departmentName ?? null);

  /** Mọi dòng khớp sổ cái thì ngân sách toàn vẹn. */
  readonly allMatched = computed(() => this.reconciliation().every((r) => r.isMatched));

  readonly totals = computed(() => {
    const rows = this.rows();

    return {
      budget: rows.reduce((sum, r) => sum + r.budgetAmount + r.adjustedAmount, 0),
      reserved: rows.reduce((sum, r) => sum + r.reservedAmount, 0),
      used: rows.reduce((sum, r) => sum + r.usedAmount, 0),
      available: rows.reduce((sum, r) => sum + r.availableAmount, 0),
    };
  });

  constructor() {
    this.loadPeriods();
  }

  transactionLabel(type: BudgetTransaction['transactionType']): string {
    return BudgetTransactionLabels[type] ?? type;
  }

  /** Giữ chỗ và đã dùng chiếm bao nhiêu phần trăm ngân sách hiệu lực. */
  usagePercent(row: DepartmentBudget): number {
    const total = row.budgetAmount + row.adjustedAmount;
    return total === 0 ? 0 : ((row.reservedAmount + row.usedAmount) / total) * 100;
  }

  /**
   * Điều chỉnh ngân sách. Dừng sự kiện click để thẻ không mở/đóng sổ cái kèm
   * theo, vì nút nằm bên trong vùng bấm của thẻ.
   */
  adjust(row: DepartmentBudget, event: MouseEvent): void {
    event.stopPropagation();

    this.dialog
      .open(AdjustBudgetDialog, { data: row, autoFocus: 'dialog' })
      .afterClosed()
      .subscribe((result: AdjustBudgetDialogResult | undefined) => {
        if (!result) {
          return;
        }

        this.budgets
          .adjust({
            departmentId: row.departmentId,
            budgetPeriodId: row.budgetPeriodId,
            amount: result.amount,
            reason: result.reason,
          })
          .subscribe({
            next: () => {
              this.notifications.success(
                `Adjusted budget for ${row.departmentName}.`,
              );
              // Nạp lại cả đối soát: điều chỉnh cũng là một dòng sổ cái.
              this.load();

              if (this.selected()?.id === row.id) {
                this.selected.set(null);
              }
            },
            error: (error: unknown) => this.notifications.error(toApiError(error).message),
          });
      });
  }

  /** Mở kỳ kế tiếp, điền sẵn mức cấp gốc của kỳ gần nhất để kế toán sửa lại. */
  openPeriod(): void {
    const latest = this.periods()[0] ?? null;

    forkJoin({
      departments: this.activeDepartments(),
      budgets: this.budgets.search({ page: 1, pageSize: 200 }, { periodId: latest?.id }),
    }).subscribe({
      next: ({ departments, budgets }) =>
        this.enterAllocations(
          {
            periodCode: null,
            year: latest ? Number(latest.endDate.slice(0, 4)) + 1 : new Date().getFullYear(),
            prefilledFrom: latest?.code ?? null,
            departments: departments.items.map((d) => ({
              id: d.id,
              name: d.name,
              amount: (latest && budgets.items.find((b) => b.departmentId === d.id)?.budgetAmount) || null,
            })),
          },
          (result) => this.budgets.openPeriod(result),
          'Opened budget period',
        ),
      error: (error: unknown) => this.notifications.error(toApiError(error).message),
    });
  }

  /** Cấp bù cho phòng chưa có ngân sách trong kỳ đang xem. */
  allocateMissing(): void {
    const period = this.selectedPeriod();

    if (!period) {
      return;
    }

    this.activeDepartments().subscribe({
      next: (departments) => {
        const missing = departments.items.filter((d) => !this.rows().some((r) => r.departmentId === d.id));

        if (missing.length === 0) {
          this.notifications.success(`Every department already has a budget in ${period.code}.`);
          return;
        }

        this.enterAllocations(
          {
            periodCode: period.code,
            year: Number(period.startDate.slice(0, 4)),
            prefilledFrom: null,
            departments: missing.map((d) => ({ id: d.id, name: d.name, amount: null })),
          },
          (result) => this.budgets.allocate(period.id, result.allocations),
          'Allocated budgets for',
        );
      },
      error: (error: unknown) => this.notifications.error(toApiError(error).message),
    });
  }

  private activeDepartments(): Observable<PagedResult<Department>> {
    return this.organization.searchDepartments({ page: 1, pageSize: 200, isActive: true });
  }

  private enterAllocations(
    data: AllocateBudgetDialogData,
    save: (result: AllocateBudgetDialogResult) => Observable<BudgetPeriod>,
    done: string,
  ): void {
    this.dialog
      .open(AllocateBudgetDialog, { data, autoFocus: 'dialog' })
      .afterClosed()
      .subscribe((result: AllocateBudgetDialogResult | undefined) => {
        if (!result) {
          return;
        }

        save(result).subscribe({
          next: (period) => {
            this.notifications.success(`${done} ${period.code}.`);
            this.selected.set(null);
            this.loadPeriods(period.id);
          },
          error: (error: unknown) => this.notifications.error(toApiError(error).message),
        });
      });
  }

  matchFor(row: DepartmentBudget): BudgetReconciliation | undefined {
    return this.reconciliation().find((r) => r.departmentBudgetId === row.id);
  }

  onPageChange(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
  }

  /** Số thẻ do chiều cao cột trái quyết định, nên trang không phải cuộn dọc. */
  onAutoRows(rows: number): void {
    this.pageSize.set(rows);
    const lastIndex = Math.max(0, Math.ceil(this.rows().length / rows) - 1);
    if (this.pageIndex() > lastIndex) {
      this.pageIndex.set(lastIndex);
    }
  }

  onTxnPageChange(event: PageEvent): void {
    this.txnPageIndex.set(event.pageIndex);
  }

  onTxnAutoRows(rows: number): void {
    this.txnPageSize.set(rows);
    const lastIndex = Math.max(0, Math.ceil(this.transactions().length / rows) - 1);
    if (this.txnPageIndex() > lastIndex) {
      this.txnPageIndex.set(lastIndex);
    }
  }

  onPeriodChange(periodId: number | null): void {
    this.periodId.set(periodId);
    this.selected.set(null);
    this.load();
  }

  select(row: DepartmentBudget): void {
    if (this.selected()?.id === row.id) {
      this.selected.set(null);
      return;
    }

    this.selected.set(row);
    this.loadingTransactions.set(true);

    this.budgets
      .getTransactions(row.departmentId, row.budgetPeriodId, { page: 1, pageSize: 50 })
      .subscribe({
        next: (result) => {
          this.transactions.set(result.items);
          this.txnPageIndex.set(0);
          this.loadingTransactions.set(false);
        },
        error: (error: unknown) => {
          this.loadingTransactions.set(false);
          this.notifications.error(toApiError(error).message);
        },
      });
  }

  private loadPeriods(selectId?: number): void {
    this.budgets.getPeriods().subscribe({
      next: (periods) => {
        this.periods.set(periods);
        // Kỳ năm sau có thể mở sẵn từ trước, nên mặc định là kỳ mới nhất đã bắt đầu.
        const today = formatDate(new Date(), 'yyyy-MM-dd', 'en-US');
        const current = periods.find((p) => p.status === 'Open' && p.startDate <= today);
        this.periodId.set(selectId ?? current?.id ?? periods[0]?.id ?? null);
        this.load();
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }

  private load(): void {
    this.loading.set(true);

    forkJoin({
      budgets: this.budgets.search(
        { page: 1, pageSize: 50, sortBy: 'departmentCode', sortDir: 'asc' },
        { periodId: this.periodId() },
      ),
      reconciliation: this.budgets.reconcile(this.periodId()),
    }).subscribe({
      next: ({ budgets, reconciliation }) => {
        this.rows.set(budgets.items);
        this.reconciliation.set(reconciliation);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }
}
