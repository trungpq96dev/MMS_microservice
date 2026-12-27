import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTabsModule } from '@angular/material/tabs';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import {
  CostCenterItem,
  MonthlyBudgetCheckRow,
  WbsUsageTraceRow,
} from '../../../core/models/budget.models';
import { Department } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { BudgetsService } from '../../../core/services/budgets.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';
import { FilterBarComponent } from '../../../shared/components/filter-bar';

function currentYearMonth(): string {
  const now = new Date();
  const y = now.getFullYear();
  const m = String(now.getMonth() + 1).padStart(2, '0');
  return `${y}-${m}`;
}

@Component({
  selector: 'app-budget-check-page',
  imports: [
    DatePipe,
    DecimalPipe,
    FilterBarComponent,
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatTabsModule,
    MatTooltipModule,
    RouterLink,
  ],
  templateUrl: './budget-check-page.html',
  styleUrl: './budget-check-page.scss',
})
export class BudgetCheckPage {
  private readonly budgets = inject(BudgetsService);
  private readonly organization = inject(OrganizationService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);

  protected readonly activeTab = signal(0);
  protected readonly loading = signal(false);
  protected readonly departments = signal<Department[]>([]);
  protected readonly costCenters = signal<CostCenterItem[]>([]);

  // --- Tab 1: Monthly Budget Check ---
  protected readonly month = signal(currentYearMonth());
  protected readonly departmentId = signal<number | null>(null);
  protected readonly searchText = signal('');
  protected readonly monthlyRows = signal<MonthlyBudgetCheckRow[]>([]);

  protected readonly monthlyTotals = computed(() => {
    let budget = 0;
    let reserved = 0;
    let used = 0;
    let remaining = 0;
    let lowCount = 0;
    for (const r of this.monthlyRows()) {
      budget += r.monthlyBudget;
      reserved += r.reservedAmount;
      used += r.usedAmount;
      remaining += r.remainingAmount;
      if (r.monthlyBudget > 0 && r.remainingAmount / r.monthlyBudget < 0.2) {
        lowCount++;
      }
    }
    return { budget, reserved, used, remaining, lowCount };
  });

  // --- Tab 2: WBS & Cost Usage Trace ---
  protected readonly traceMonth = signal(currentYearMonth());
  protected readonly traceDeptId = signal<number | null>(null);
  protected readonly traceWbs = signal('');
  protected readonly traceCostCenter = signal('');
  protected readonly traceRequest = signal('');
  protected readonly traceMaterial = signal('');
  protected readonly traceRows = signal<WbsUsageTraceRow[]>([]);
  protected readonly tracePageIndex = signal(0);
  protected readonly tracePageSize = signal(15);

  protected readonly pagedTraceRows = computed(() => {
    const start = this.tracePageIndex() * this.tracePageSize();
    return this.traceRows().slice(start, start + this.tracePageSize());
  });

  protected readonly traceTotals = computed(() => {
    const reqSet = new Set<number>();
    let qtyReq = 0;
    let qtyIssued = 0;
    let budgetAmt = 0;
    let issuedAmt = 0;
    for (const r of this.traceRows()) {
      reqSet.add(r.issueRequestId);
      qtyReq += r.requestedQuantity;
      qtyIssued += r.issuedQuantity;
      budgetAmt += r.budgetAmount;
      issuedAmt += r.issuedAmount;
    }
    return {
      requests: reqSet.size,
      lines: this.traceRows().length,
      qtyReq,
      qtyIssued,
      budgetAmt,
      issuedAmt,
    };
  });

  // --- Top-up request modal ---
  protected readonly topUpTarget = signal<MonthlyBudgetCheckRow | null>(null);
  protected readonly topUpAmount = signal<number>(5000000);
  protected readonly topUpReason = signal('');
  protected readonly topUpBusy = signal(false);

  // --- New WBS modal (Accounting / Admin) ---
  protected readonly canManageWbs = computed(() =>
    this.auth.hasPermission('Budgets.Adjust') || this.auth.hasAnyRole(['Admin', 'Accounting']),
  );
  protected readonly showNewWbs = signal(false);
  protected readonly newWbsDeptId = signal<number | null>(null);
  protected readonly newWbsCcId = signal<number | null>(null);
  protected readonly newWbsCategory = signal<'OPX' | 'CAP' | 'MNT' | 'PRJ'>('OPX');
  protected readonly newWbsCode = signal('');
  protected readonly newWbsName = signal('');
  protected readonly newWbsMonthlyBudget = signal<number>(10000000);
  protected readonly newWbsContactName = signal('');
  protected readonly newWbsContactEmail = signal('');
  protected readonly newWbsContactPhone = signal('');
  protected readonly newWbsBusy = signal(false);

  protected readonly filteredNewWbsCostCenters = computed(() => {
    const deptId = this.newWbsDeptId();
    return this.costCenters().filter((c) => !deptId || c.departmentId === deptId);
  });

  constructor() {
    this.organization
      .searchDepartments({ page: 1, pageSize: 100, sortBy: 'code', sortDir: 'asc' })
      .subscribe({ next: (res) => this.departments.set(res.items) });
    this.budgets.getCostCenters().subscribe({ next: (res) => this.costCenters.set(res) });

    this.loadMonthly();
    this.loadTrace();
  }

  protected loadMonthly(): void {
    this.loading.set(true);
    this.budgets
      .getMonthlyCheck({
        month: this.month() || currentYearMonth(),
        departmentId: this.departmentId(),
        q: this.searchText().trim() || null,
      })
      .subscribe({
        next: (rows) => {
          this.monthlyRows.set(rows);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.loading.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected resetMonthly(): void {
    this.month.set(currentYearMonth());
    this.departmentId.set(null);
    this.searchText.set('');
    this.loadMonthly();
  }

  protected loadTrace(): void {
    this.loading.set(true);
    this.tracePageIndex.set(0);
    this.budgets
      .getWbsUsage({
        month: this.traceMonth() || null,
        departmentId: this.traceDeptId(),
        wbsCode: this.traceWbs().trim() || null,
        costCenterCode: this.traceCostCenter().trim() || null,
        requestNumber: this.traceRequest().trim() || null,
        material: this.traceMaterial().trim() || null,
      })
      .subscribe({
        next: (rows) => {
          this.traceRows.set(rows);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.loading.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected resetTrace(): void {
    this.traceMonth.set(currentYearMonth());
    this.traceDeptId.set(null);
    this.traceWbs.set('');
    this.traceCostCenter.set('');
    this.traceRequest.set('');
    this.traceMaterial.set('');
    this.loadTrace();
  }

  protected onTracePage(event: PageEvent): void {
    this.tracePageIndex.set(event.pageIndex);
    this.tracePageSize.set(event.pageSize);
  }

  /** Nhảy thẳng từ 1 dòng WBS ở Tab 1 sang Tab 2 xem chi tiết Request/Part. */
  protected inspectWbsUsage(row: MonthlyBudgetCheckRow): void {
    this.traceMonth.set(row.yearMonth);
    this.traceDeptId.set(row.departmentId);
    this.traceWbs.set(row.wbsCode);
    this.traceCostCenter.set('');
    this.traceRequest.set('');
    this.traceMaterial.set('');
    this.activeTab.set(1);
    this.loadTrace();
  }

  protected usagePercent(row: MonthlyBudgetCheckRow): number {
    if (row.monthlyBudget <= 0) return 0;
    const spent = row.reservedAmount + row.usedAmount;
    return Math.min(100, Math.max(0, Math.round((spent / row.monthlyBudget) * 100)));
  }

  protected remainingTone(row: MonthlyBudgetCheckRow): 'ok' | 'low' | 'empty' {
    if (row.remainingAmount <= 0) return 'empty';
    if (row.monthlyBudget > 0 && row.remainingAmount / row.monthlyBudget < 0.2) return 'low';
    return 'ok';
  }

  // --- Top-up Modal ---
  protected openTopUp(row: MonthlyBudgetCheckRow): void {
    this.topUpTarget.set(row);
    this.topUpAmount.set(row.remainingAmount < 0 ? Math.abs(row.remainingAmount) + 5000000 : 5000000);
    this.topUpReason.set('');
  }

  protected closeTopUp(): void {
    this.topUpTarget.set(null);
  }

  protected submitTopUp(): void {
    const target = this.topUpTarget();
    if (!target) return;
    if (!this.topUpAmount() || this.topUpAmount() <= 0) {
      this.notifications.error('Requested top-up amount must be greater than 0.');
      return;
    }
    if (!this.topUpReason().trim()) {
      this.notifications.error('Please enter a reason for the budget top-up request.');
      return;
    }

    this.topUpBusy.set(true);
    this.budgets
      .requestTopUp({
        yearMonth: target.yearMonth,
        departmentId: target.departmentId,
        costCenterId: target.costCenterId,
        wbsCodeId: target.wbsCodeId,
        requestedAmount: this.topUpAmount(),
        reason: this.topUpReason().trim(),
      })
      .subscribe({
        next: (res) => {
          this.topUpBusy.set(false);
          this.topUpTarget.set(null);
          this.notifications.success(
            `Top-up request sent to ${res.contactName} (${res.contactEmail}) for ${res.requestedAmount.toLocaleString('en-US')} ₫.`,
          );
          this.loadMonthly();
        },
        error: (err: unknown) => {
          this.topUpBusy.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  // --- New WBS Modal with Formula Suggestion ---
  protected openNewWbs(): void {
    const firstDept = this.departments()[0]?.id ?? null;
    this.newWbsDeptId.set(firstDept);
    this.onNewWbsDeptChange(firstDept);
    this.newWbsCategory.set('OPX');
    this.newWbsName.set('');
    this.newWbsMonthlyBudget.set(10000000);
    this.suggestWbsCode();
    this.showNewWbs.set(true);
  }

  protected onNewWbsDeptChange(deptId: number | null): void {
    this.newWbsDeptId.set(deptId);
    const cc = this.costCenters().find((c) => c.departmentId === deptId && c.isDefault)
      ?? this.costCenters().find((c) => c.departmentId === deptId)
      ?? null;
    this.newWbsCcId.set(cc?.id ?? null);
    if (cc) {
      this.newWbsContactName.set(cc.contactName);
      this.newWbsContactEmail.set(cc.contactEmail);
      this.newWbsContactPhone.set(cc.contactPhone ?? '');
    }
    this.suggestWbsCode();
  }

  /** Gợi ý tự sinh mã WBS theo công thức <CATEGORY>-<YEAR>-<DEPT>-<SEQ> (vẫn cho sửa tay). */
  protected suggestWbsCode(): void {
    const dept = this.departments().find((d) => d.id === this.newWbsDeptId());
    const deptCode = dept?.code ?? 'DEPT';
    const year = new Date().getFullYear();
    const cat = this.newWbsCategory();
    const prefix = `${cat}-${year}-${deptCode}-`;
    const existingCount = this.monthlyRows().filter((r) => r.wbsCode.startsWith(prefix)).length;
    const seq = String(existingCount + 1).padStart(2, '0');
    this.newWbsCode.set(`${prefix}${seq}`);
  }

  protected saveNewWbs(): void {
    if (!this.newWbsDeptId() || !this.newWbsCcId()) {
      this.notifications.error('Please select a department and cost center.');
      return;
    }
    if (!this.newWbsCode().trim() || !this.newWbsName().trim()) {
      this.notifications.error('WBS Code and Name are required.');
      return;
    }

    this.newWbsBusy.set(true);
    this.budgets
      .createWbsCode({
        code: this.newWbsCode().trim(),
        name: this.newWbsName().trim(),
        category: this.newWbsCategory(),
        costCenterId: this.newWbsCcId()!,
        departmentId: this.newWbsDeptId()!,
        monthlyBudget: this.newWbsMonthlyBudget(),
        contactName: this.newWbsContactName().trim(),
        contactEmail: this.newWbsContactEmail().trim(),
        contactPhone: this.newWbsContactPhone().trim() || null,
      })
      .subscribe({
        next: (created) => {
          this.newWbsBusy.set(false);
          this.showNewWbs.set(false);
          this.notifications.success(`Created WBS ${created.code} (${created.name}).`);
          this.loadMonthly();
        },
        error: (err: unknown) => {
          this.newWbsBusy.set(false);
          this.notifications.error(toApiError(err).message);
        },
      });
  }

  protected exportTraceCsv(): void {
    const header = [
      'WBS Code',
      'WBS Name',
      'Cost Center',
      'Department',
      'Request #',
      'Request Date',
      'Approval Status',
      'Fulfillment Status',
      'Requester',
      'Part Code',
      'Material Name',
      'UoM',
      'Qty Requested',
      'Qty Issued',
      'Unit Price',
      'Budget Amount',
      'Issued Amount',
    ];
    const rows = this.traceRows().map((r) => [
      r.wbsCode,
      `"${r.wbsName.replace(/"/g, '""')}"`,
      r.costCenterCode,
      r.departmentCode,
      r.requestNumber,
      r.requestDate.slice(0, 10),
      r.approvalStatus,
      r.fulfillmentStatus,
      `"${r.requesterFullName.replace(/"/g, '""')}"`,
      r.materialCode,
      `"${r.materialName.replace(/"/g, '""')}"`,
      r.uomCode,
      r.requestedQuantity,
      r.issuedQuantity,
      r.unitPrice,
      r.budgetAmount,
      r.issuedAmount,
    ]);
    const csv = '\uFEFF' + [header.join(','), ...rows.map((r) => r.join(','))].join('\r\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `WBS-Usage-${this.traceMonth() || 'All'}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }
}
