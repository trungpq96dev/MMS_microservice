import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormArray, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { of, switchMap, tap } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { CostCenterItem } from '../../../core/models/budget.models';
import { IssueRequestDetail } from '../../../core/models/issue-request.models';
import { Department, MaterialListItem, Warehouse } from '../../../core/models/master-data.models';
import { toApiError } from '../../../core/services/api-error';
import { BudgetsService } from '../../../core/services/budgets.service';
import { InventoryService } from '../../../core/services/inventory.service';
import {
  IssueApprovalRulesService,
  ResolvedApprover,
} from '../../../core/services/issue-approval-rules.service';
import { IssueRequestsService } from '../../../core/services/issue-requests.service';
import { MaterialsService } from '../../../core/services/materials.service';
import { NotificationService } from '../../../core/services/notification.service';
import { OrganizationService } from '../../../core/services/organization.service';

@Component({
  selector: 'app-issue-request-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    DecimalPipe,
    DatePipe,
    MatAutocompleteModule,
    MatButtonModule,
    MatIconModule,
    MatSelectModule,
    MatTooltipModule,
    MatProgressBarModule,
  ],
  templateUrl: './issue-request-form.html',
  styleUrl: './issue-request-form.scss',
})
export class IssueRequestFormPage {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly requests = inject(IssueRequestsService);
  private readonly approvalRules = inject(IssueApprovalRulesService);
  private readonly materials = inject(MaterialsService);
  private readonly organization = inject(OrganizationService);
  private readonly budgets = inject(BudgetsService);
  private readonly inventory = inject(InventoryService);
  private readonly notifications = inject(NotificationService);
  private readonly router = inject(Router);
  protected readonly dialogRef = inject(
    MatDialogRef<IssueRequestFormPage, IssueRequestDetail | null>,
    { optional: true },
  );

  readonly today = new Date();
  readonly minRequiredDate = formatLocalDate(this.today);
  readonly currentUser = this.auth.user;

  /**
   * Phiếu nháp đã tạo được ở lần bấm trước, nếu có. Màn hình sống tới khi
   * điều hướng đi, nên nó đủ để lần bấm sau không tạo phiếu thứ hai (D30).
   */
  private readonly createdDraft = signal<{ id: number; rowVersion: string } | null>(null);

  readonly saving = signal(false);
  readonly submitMode = signal<'draft' | 'submit' | null>(null);
  readonly errorMessage = signal<string | null>(null);

  readonly warehouses = signal<Warehouse[]>([]);
  readonly departments = signal<Department[]>([]);
  readonly costCenters = signal<CostCenterItem[]>([]);
  readonly resolvedApprover = signal<ResolvedApprover | null>(null);
  readonly materialOptions = signal<MaterialListItem[]>([]);
  /** Map materialId -> tồn khả dụng tại kho đang chọn. */
  readonly stockByMaterial = signal<Record<number, number>>({});

  /** Thông tin phòng ban & tài khoản Leader phê duyệt của người đang đăng nhập. */
  readonly currentDepartment = computed(() => {
    const deptId = this.currentUser()?.departmentId;
    if (!deptId) {
      return null;
    }
    return this.departments().find((d) => d.id === deptId) ?? null;
  });

  readonly departmentDisplay = computed(
    () => this.currentDepartment()?.name ?? this.currentUser()?.departmentName ?? 'No Department Assigned',
  );

  readonly leaderDisplay = computed(() => {
    const resolved = this.resolvedApprover();
    if (resolved?.leaderFullName) {
      return `${resolved.leaderFullName} (${resolved.leaderUserName})`;
    }
    const dept = this.currentDepartment();
    if (dept?.managerUserName) {
      return dept.managerUserName;
    }
    return 'No Leader Assigned';
  });

  readonly leaderTooltip = computed(() => {
    const r = this.resolvedApprover();
    if (!r?.leaderFullName) {
      return 'No approval rule configured in the Approval Matrix';
    }
    const parts = [
      `Level 1 Approver: ${r.leaderFullName} (${r.leaderUserName})`,
      r.leaderEmail ? `Email: ${r.leaderEmail}` : null,
      r.leaderPhone ? `Phone: ${r.leaderPhone}` : null,
      r.backupLeaderFullName ? `Backup: ${r.backupLeaderFullName}` : null,
      r.gpsFullName ? `Level 2 GPS: ${r.gpsFullName}` : null,
    ].filter(Boolean);
    return parts.join(' · ');
  });

  readonly form = this.fb.nonNullable.group({
    warehouseId: [0, [Validators.required, Validators.min(1)]],
    costCenterId: [null as number | null, [Validators.required]],
    requiredDate: ['', [Validators.required]],
    notes: ['', [Validators.maxLength(500)]],
    lines: this.fb.array([this.createLine()]),
  });

  readonly notesLength = signal(0);
  readonly totals = signal({ lineCount: 0, totalQty: 0, total: 0, budget: 0, exempt: 0 });

  constructor() {
    this.organization.searchWarehouses({ page: 1, pageSize: 100, isActive: true }).subscribe({
      next: (res) => {
        this.warehouses.set(res.items);
        if (res.items.length > 0 && !this.form.controls.warehouseId.value) {
          const defaultWh = res.items.find((w) => w.warehouseType === 'GPS') ?? res.items[0];
          this.form.controls.warehouseId.setValue(defaultWh.id);
          this.loadStockForWarehouse(defaultWh.id);
        }
      },
    });

    const deptId = this.currentUser()?.departmentId ?? null;
    if (deptId) {
      this.budgets.getCostCenters(deptId).subscribe({
        next: (ccs) => {
          const own = ccs.filter((c) => c.departmentId === deptId);
          this.costCenters.set(own);
          const def = own.find((c) => c.isDefault) ?? own[0];
          if (def && !this.form.controls.costCenterId.value) {
            this.form.controls.costCenterId.setValue(def.id);
          }
        },
      });
    } else {
      this.costCenters.set([]);
    }

    this.organization.searchDepartments({ page: 1, pageSize: 100 }).subscribe({
      next: (res) => this.departments.set(res.items),
    });

    this.approvalRules.resolveForMe().subscribe({
      next: (resolved) => this.resolvedApprover.set(resolved),
      error: () => undefined,
    });

    this.materials
      .search({ page: 1, pageSize: 200, isActive: true, sortBy: 'materialCode', sortDir: 'asc' }, { onlyValid: true })
      .subscribe({
        next: (res) => this.materialOptions.set(res.items),
      });

    this.form.controls.notes.valueChanges.subscribe((val) => {
      this.notesLength.set((val ?? '').length);
    });
  }

  get lines(): FormArray {
    return this.form.controls.lines;
  }

  onWarehouseChange(warehouseId: number): void {
    this.loadStockForWarehouse(warehouseId);
  }

  materialById(id: number): MaterialListItem | undefined {
    return this.materialOptions().find((m) => m.id === id);
  }

  stockOf(materialId: number): number {
    if (!materialId) {
      return 0;
    }
    return this.stockByMaterial()[materialId] ?? 0;
  }

  stockTone(materialId: number, requestedQty: number): 'ok' | 'low' | 'empty' {
    const avail = this.stockOf(materialId);
    if (avail <= 0) {
      return 'empty';
    }
    if (requestedQty > avail) {
      return 'low';
    }
    return 'ok';
  }

  materialIcon(material: MaterialListItem | undefined): string {
    const cat = (material?.categoryName ?? '').toLowerCase();
    if (cat.includes('dầu') || cat.includes('hóa chất') || cat.includes('sơn')) return 'oil_barrel';
    if (cat.includes('điện') || cat.includes('cảm biến') || cat.includes('tự động')) return 'memory';
    if (cat.includes('khí nén') || cat.includes('thủy lực')) return 'settings_input_component';
    if (cat.includes('dụng cụ') || cat.includes('cắt')) return 'construction';
    if (cat.includes('đo')) return 'straighten';
    return 'precision_manufacturing';
  }

  lineAmount(index: number): number {
    const line = this.lines.at(index);
    const material = this.materialById(line.value.materialId ?? 0);
    const quantity = Number(line.value.requestedQuantity ?? 0);

    return material && quantity > 0 ? material.standardPrice * quantity : 0;
  }

  displayMaterial = (value: MaterialListItem | string | null): string => {
    if (!value) return '';
    if (typeof value === 'string') return value;
    return `${value.materialCode} — ${value.materialName}`;
  };

  filteredMaterialsForRow(index: number): MaterialListItem[] {
    const rawVal = this.lines.at(index)?.value.searchText;
    const raw = typeof rawVal === 'string' ? rawVal.trim() : '';
    const all = this.materialOptions();
    if (!raw) {
      return all.slice(0, 15);
    }
    const term = normalizeText(raw);
    return all
      .filter(
        (m) =>
          normalizeText(m.materialCode).includes(term) ||
          normalizeText(m.materialName).includes(term) ||
          normalizeText(m.categoryName ?? '').includes(term),
      )
      .slice(0, 15);
  }

  isMaterialUsedElsewhere(rowIndex: number, materialId: number): boolean {
    return this.lines.controls.some((c, idx) => idx !== rowIndex && c.value.materialId === materialId);
  }

  selectRowMaterial(index: number, material: MaterialListItem): void {
    this.lines.at(index).patchValue({
      materialId: material.id,
      searchText: `${material.materialCode} — ${material.materialName}`,
    });
    this.recalculate();
  }

  clearRowMaterial(index: number): void {
    this.lines.at(index).patchValue({
      materialId: 0,
      searchText: '',
    });
    this.recalculate();
  }

  addLine(): void {
    this.lines.push(this.createLine());
    this.recalculate();
  }

  removeLine(index: number): void {
    if (this.lines.length === 1) {
      this.lines.at(0).patchValue({ materialId: 0, searchText: '', requestedQuantity: 1, note: '' });
      this.recalculate();
      return;
    }
    this.lines.removeAt(index);
    this.recalculate();
  }

  recalculate(): void {
    let lineCount = 0;
    let totalQty = 0;
    let total = 0;
    let budget = 0;

    for (const line of this.lines.controls) {
      const material = this.materialById(line.value.materialId ?? 0);
      const quantity = Number(line.value.requestedQuantity ?? 0);

      if (!material || quantity <= 0) {
        continue;
      }

      lineCount++;
      totalQty += quantity;
      const amount = material.standardPrice * quantity;
      total += amount;

      if (material.budgetRequired) {
        budget += amount;
      }
    }

    this.totals.set({ lineCount, totalQty, total, budget, exempt: total - budget });
  }

  save(submitAfterCreate = false): void {
    if (this.saving()) {
      return;
    }

    const value = this.form.getRawValue();
    if (!value.warehouseId || value.warehouseId < 1) {
      this.errorMessage.set('No default issue warehouse found in the system. Please refresh the page and try again.');
      return;
    }

    if (!value.costCenterId) {
      const msg = 'Cost Center is required.';
      this.errorMessage.set(msg);
      this.notifications.error(msg);
      return;
    }

    const expDate = value.requiredDate?.trim() ?? '';
    if (!expDate) {
      const msg = 'Expected Receipt Date is required.';
      this.errorMessage.set(msg);
      this.notifications.error(msg);
      return;
    }

    if (expDate < this.minRequiredDate) {
      const msg = 'Expected Receipt Date cannot be earlier than today.';
      this.errorMessage.set(msg);
      this.notifications.error(msg);
      return;
    }

    const validLines = value.lines.filter((l) => (l.materialId ?? 0) > 0 && Number(l.requestedQuantity) > 0);
    if (validLines.length === 0) {
      this.form.markAllAsTouched();
      this.errorMessage.set('Please select at least one material with a quantity greater than 0.');
      return;
    }

    const duplicate = validLines
      .map((l) => l.materialId)
      .find((id, index, all) => all.indexOf(id) !== index);

    if (duplicate) {
      this.errorMessage.set('Each material can only appear once in a request.');
      return;
    }

    this.saving.set(true);
    this.submitMode.set(submitAfterCreate ? 'submit' : 'draft');
    this.errorMessage.set(null);

    const trimmedNotes = value.notes?.trim() || '';
    const createPayload = {
      warehouseId: value.warehouseId,
      requiredDate: value.requiredDate || null,
      purpose: trimmedNotes || `Material issue request - ${this.departmentDisplay()}`,
      notes: null as string | null,
      costCenterId: value.costCenterId ?? null,
      wbsCodeId: null,
      lines: validLines.map((line) => ({
        materialId: line.materialId!,
        requestedQuantity: Number(line.requestedQuantity),
        requiredDate: null,
        note: line.note?.trim() || null,
      })),
    };

    /* D30: "Tạo và gửi" là hai lệnh. Tạo xong mà gửi lỗi — mất mạng, hết
       phiên, backend từ chối — thì phiếu nháp ĐÃ nằm trong database. Bấm lại
       mà vẫn gọi create là có hai phiếu giống hệt nhau. Nhớ phiếu của lần tạo
       đầu rồi lần sau chỉ cập nhật và gửi. */
    const draft = this.createdDraft();

    const saved$ = draft
      ? this.requests.update(draft.id, { ...createPayload, rowVersion: draft.rowVersion })
      : this.requests.create(createPayload);

    const request$ = saved$.pipe(
      tap((saved) => this.createdDraft.set({ id: saved.id, rowVersion: saved.rowVersion })),
      switchMap((saved) => (submitAfterCreate ? this.requests.submit(saved.id) : of(saved))),
    );

    request$.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.submitMode.set(null);
        this.notifications.success(
          submitAfterCreate
            ? `Created and submitted request ${saved.requestNumber} for approval.`
            : `Saved request ${saved.requestNumber}.`,
        );
        if (this.dialogRef) {
          this.dialogRef.close(saved);
        } else {
          void this.router.navigate(['/issue-requests'], {
            queryParams: { mine: '1', highlight: saved.id },
          });
        }
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.submitMode.set(null);
        this.errorMessage.set(toApiError(error).message);
      },
    });
  }

  selectedCostCenterCode(): string {
    const id = this.form.controls.costCenterId.value;
    const cc = this.costCenters().find((c) => c.id === id);
    return cc ? cc.code : '— No Cost Center —';
  }

  closeDialog(): void {
    this.dialogRef?.close(null);
  }

  private loadStockForWarehouse(warehouseId: number): void {
    if (!warehouseId) {
      this.stockByMaterial.set({});
      return;
    }
    this.inventory.searchBalances({ page: 1, pageSize: 200 }, { warehouseId }).subscribe({
      next: (res) => {
        const map: Record<number, number> = {};
        for (const item of res.items) {
          map[item.materialId] = item.availableQuantity;
        }
        this.stockByMaterial.set(map);
      },
      error: () => this.stockByMaterial.set({}),
    });
  }

  private createLine() {
    return this.fb.nonNullable.group({
      materialId: [0, [Validators.required, Validators.min(1)]],
      searchText: [''],
      requestedQuantity: [1, [Validators.required, Validators.min(0.0001)]],
      note: [''],
    });
  }
}

function formatLocalDate(date: Date): string {
  const year = date.getFullYear();
  const month = `${date.getMonth() + 1}`.padStart(2, '0');
  const day = `${date.getDate()}`.padStart(2, '0');
  return `${year}-${month}-${day}`;
}

function normalizeText(value: string): string {
  return value
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .toLowerCase();
}
