import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { RouteRoles } from '../../core/auth/role-permissions';
import { RoleCodes, RoleLabels } from '../../core/models/auth.models';
import {
  Dashboard,
  DashboardAlert,
  DashboardBudget,
  DashboardStat,
} from '../../core/models/dashboard.models';
import { toApiError } from '../../core/services/api-error';
import { DashboardService } from '../../core/services/dashboard.service';
import { NotificationService } from '../../core/services/notification.service';

type Tone = 'info' | 'success' | 'warning' | 'danger';

/** Tab của khối "Your queue". */
export type QueueTab = 'approvals' | 'picking' | 'lowStock';

interface StatMeta {
  icon: string;
  tone: 'blue' | 'emerald' | 'violet' | 'amber' | 'cyan' | 'rose';
  route: string;
  roles?: readonly string[];
}

/** Thẻ KPI sau khi đã gắn icon, route và chip mức khẩn. */
export interface StatCard extends DashboardStat {
  icon: string;
  tone: string;
  route: string | null;
  chipText: string | null;
  chipTone: 'danger' | 'warning' | null;
}

/** Một dòng trong hàng đợi công việc. */
export interface QueueRow {
  key: string;
  code: string;
  title: string;
  meta: string;
  age: string;
  ageTone: 'late' | 'warn' | 'calm';
  action: string;
  route: string | null;
  pillTone: 'blue' | 'cyan' | 'rose';
}

/** Một mục trong dòng sự kiện gộp (activity + alert). */
export interface FeedRow {
  key: string;
  tone: Tone;
  text: string;
  at: string;
  route: string | null;
}

const STAT_META: Record<string, StatMeta> = {
  materials:        { icon: 'inventory_2',    tone: 'blue',    route: '/materials' },
  inventory:        { icon: 'deployed_code',  tone: 'emerald', route: '/inventory' },
  inventoryValue:   { icon: 'payments',       tone: 'violet',  route: '/inventory' },
  pendingApprovals: { icon: 'fact_check',     tone: 'amber',   route: '/issue-requests', roles: RouteRoles.Approvals },
  activePicking:    { icon: 'local_shipping', tone: 'cyan',    route: '/picking/desktop', roles: RouteRoles.WarehouseOps },
  lowStock:         { icon: 'warning_amber',  tone: 'rose',    route: '#low-stock' },
};

const DECISION_KEYS = ['pendingApprovals', 'activePicking'] as const;
const STOCK_KEYS = ['inventoryValue', 'lowStock'] as const;
const CONTEXT_KEYS = ['materials', 'inventory'] as const;

const DAY_OPTIONS = [
  { value: 7, label: '7 days' },
  { value: 30, label: '30 days' },
  { value: 90, label: '90 days' },
] as const;

/** Phiếu chờ duyệt quá ngưỡng này (giờ) thì coi là trễ hạn. */
const APPROVAL_OVERDUE_HOURS = 8;
/** Phiên lấy hàng sắp hết hạn giữ trong ngưỡng này (phút). */
const PICKING_EXPIRY_MINUTES = 45;
/** Số dòng hiển thị trong hàng đợi trước khi phải bấm "View all". */
const QUEUE_PREVIEW_SIZE = 5;

@Component({
  selector: 'app-dashboard',
  imports: [
    DatePipe,
    NgTemplateOutlet,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    RouterLink,
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class DashboardPage {
  private readonly dashboard = inject(DashboardService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly user = this.auth.user;
  readonly loading = signal(true);
  readonly data = signal<Dashboard | null>(null);
  readonly selectedDays = signal<number>(7);
  readonly taskTab = signal<QueueTab>('approvals');
  readonly dayOptions = DAY_OPTIONS;

  readonly selectedDaysLabel = computed(
    () => DAY_OPTIONS.find((d) => d.value === this.selectedDays())?.label ?? '7 days',
  );

  readonly canViewBudgets = computed(() => this.auth.hasAnyRole(RouteRoles.Budgets));
  readonly canViewApprovals = computed(() => this.auth.hasAnyRole(RouteRoles.Approvals));
  readonly canViewPicking = computed(() => this.auth.hasAnyRole(RouteRoles.WarehouseOps));
  readonly canViewAuditLogs = computed(() => this.auth.hasAnyRole(RouteRoles.Operations));
  readonly canCreatePo = computed(() => this.auth.hasAnyRole(RouteRoles.PurchaseOrdersWrite));

  /**
   * Nhãn vai trò chính, hiện ở dòng phụ của tiêu đề. Bỏ qua khi trùng họ tên
   * (tài khoản Admin có fullName đúng bằng nhãn vai trò) để khỏi lặp chữ.
   */
  readonly roleLabel = computed(() => {
    const code = this.user()?.roles?.[0];
    if (!code) return null;
    const label = RoleLabels[code] ?? code;
    return label === this.user()?.fullName ? null : label;
  });

  // ------------------------------------------------------------------ dữ liệu thô

  readonly approvals = computed(() => {
    const items = this.data()?.pendingApprovals ?? [];
    const scoped = this.auth.hasAnyRole([RoleCodes.Admin])
      ? items
      : this.auth.hasAnyRole([RoleCodes.Gps])
        ? items.filter((i) => i.status === 'LeaderApproved')
        : this.auth.hasAnyRole([RoleCodes.Leader])
          ? items.filter((i) => i.status === 'Submitted')
          : [];
    // Chờ lâu nhất lên đầu.
    return [...scoped].sort((a, b) => this.ms(a.at) - this.ms(b.at));
  });

  readonly picking = computed(() => {
    const items = this.data()?.activePicking ?? [];
    // Sắp hết hạn giữ phiên lên đầu; phiếu không có hạn xếp sau.
    return [...items].sort((a, b) => this.dueMs(a.dueAt) - this.dueMs(b.dueAt));
  });

  readonly lowStock = computed(() => {
    const rows = this.data()?.lowStock ?? [];
    // Thiếu nặng nhất (tỷ lệ tồn / mức tối thiểu thấp nhất) lên đầu.
    return [...rows].sort(
      (a, b) =>
        this.coverageRatio(a.onHandQuantity, a.minStockLevel) -
        this.coverageRatio(b.onHandQuantity, b.minStockLevel),
    );
  });

  readonly budgets = computed(() => {
    const rows = this.data()?.budgets ?? [];
    if (this.auth.hasAnyRole([RoleCodes.Admin, RoleCodes.Accounting, RoleCodes.Pm, RoleCodes.Gps])) {
      return rows;
    }
    const deptId = this.user()?.departmentId;
    return deptId == null ? [] : rows.filter((b) => b.departmentId === deptId);
  });

  /** Ngân sách phòng ban của chính người dùng, dùng làm số liệu chính của thẻ. */
  readonly primaryBudget = computed(() => {
    const rows = this.budgets();
    const deptId = this.user()?.departmentId;
    return rows.find((b) => b.departmentId === deptId) ?? rows[0] ?? null;
  });

  readonly otherBudgets = computed(() => {
    const primary = this.primaryBudget();
    return primary ? this.budgets().filter((b) => b.departmentId !== primary.departmentId) : [];
  });

  readonly flow = computed(() => this.data()?.monthlyFlow ?? []);
  readonly alerts = computed(() => this.data()?.systemAlerts ?? []);

  // ------------------------------------------------------------------ số đếm mức khẩn

  readonly overdueApprovals = computed(
    () => this.approvals().filter((t) => this.hoursSince(t.at) >= APPROVAL_OVERDUE_HOURS).length,
  );

  readonly expiringPicking = computed(
    () =>
      this.picking().filter((t) => {
        if (!t.dueAt) return false;
        const mins = this.minutesUntil(t.dueAt);
        return mins <= PICKING_EXPIRY_MINUTES;
      }).length,
  );

  readonly outOfStockCount = computed(
    () => this.lowStock().filter((r) => r.onHandQuantity <= 0).length,
  );

  // ------------------------------------------------------------------ KPI

  /** Các thẻ KPI nhóm "cần ra quyết định". */
  readonly decisionStats = computed(() => this.cardsFor(DECISION_KEYS));
  /** Các thẻ KPI nhóm "trạng thái kho". */
  readonly stockStats = computed(() => this.cardsFor(STOCK_KEYS));
  /** Số đếm tra cứu, hạ xuống dòng ngữ cảnh dưới dải KPI. */
  readonly contextStats = computed(() => this.cardsFor(CONTEXT_KEYS));

  // ------------------------------------------------------------------ dải cảnh báo

  /** Tối đa 3 cảnh báo nguy cấp, hiện thành dải trên đầu trang. */
  readonly criticalAlerts = computed(() =>
    this.alerts()
      .filter((a) => a.severity === 'danger' || a.severity === 'warning')
      .slice(0, 3),
  );

  // ------------------------------------------------------------------ hàng đợi

  readonly activeTaskTab = computed<QueueTab>(() => {
    const wanted = this.taskTab();
    if (this.tabAllowed(wanted)) return wanted;
    if (this.canViewApprovals()) return 'approvals';
    if (this.canViewPicking()) return 'picking';
    return 'lowStock';
  });

  readonly queueTabs = computed(() =>
    (
      [
        { key: 'approvals' as const, label: 'Approvals', count: this.approvals().length },
        { key: 'picking' as const, label: 'Picking', count: this.picking().length },
        { key: 'lowStock' as const, label: 'Low stock', count: this.lowStock().length },
      ]
    ).filter((t) => this.tabAllowed(t.key)),
  );

  /** Toàn bộ dòng của tab đang mở. */
  readonly queueRows = computed<QueueRow[]>(() => {
    switch (this.activeTaskTab()) {
      case 'approvals':
        return this.approvals().map((t) => ({
          key: `a-${t.entityId}`,
          code: t.number,
          title: t.title || 'Material issue request',
          meta: `${t.actorName} · ${t.statusLabel}`,
          age: this.relativeTime(t.at),
          ageTone:
            this.hoursSince(t.at) >= APPROVAL_OVERDUE_HOURS
              ? 'late'
              : this.hoursSince(t.at) >= 2
                ? 'warn'
                : 'calm',
          action: 'Review',
          route: t.route,
          pillTone: 'blue',
        }));

      case 'picking':
        return this.picking().map((t) => ({
          key: `p-${t.entityId}`,
          code: t.number,
          title: t.title || 'Picking session',
          meta: `${t.actorName} · claimed ${this.relativeTime(t.at)}`,
          age: this.holdLabel(t.dueAt),
          ageTone: this.holdTone(t.dueAt),
          action: 'Open',
          route: t.route,
          pillTone: 'cyan',
        }));

      default:
        return this.lowStock().map((r) => ({
          key: `s-${r.materialId}-${r.warehouseCode}`,
          code: r.materialCode,
          title: `${r.materialName} · ${r.warehouseCode}`,
          meta: `On hand ${this.money(r.onHandQuantity)} ${r.uomCode} of min ${this.money(r.minStockLevel)}`,
          age: `−${this.money(r.shortfallQuantity)} ${r.uomCode}`,
          ageTone: r.onHandQuantity <= 0 ? 'late' : 'warn',
          action: this.canCreatePo() ? 'Order' : 'View',
          route: this.canCreatePo() ? '/purchase-orders/new' : '/inventory',
          pillTone: 'rose',
        }));
    }
  });

  /** Chỉ các dòng hiển thị trong thẻ; phần còn lại nằm sau "View all". */
  readonly queuePreview = computed(() => this.queueRows().slice(0, QUEUE_PREVIEW_SIZE));

  readonly queueLink = computed(() => {
    switch (this.activeTaskTab()) {
      case 'approvals':
        return '/issue-requests';
      case 'picking':
        return '/picking/desktop';
      default:
        return '/inventory';
    }
  });

  readonly queueEmptyText = computed(() => {
    switch (this.activeTaskTab()) {
      case 'approvals':
        return 'No requests pending your approval.';
      case 'picking':
        return 'No picking sessions are currently claimed.';
      default:
        return 'All materials are at or above their minimum stock level.';
    }
  });

  // ------------------------------------------------------------------ biểu đồ

  readonly flowTotals = computed(() => {
    const rows = this.flow();
    const received = rows.reduce((sum, r) => sum + r.receivedQuantity, 0);
    const issued = rows.reduce((sum, r) => sum + r.issuedQuantity, 0);
    return { received, issued, net: received - issued };
  });

  readonly flowMax = computed(() => {
    const rows = this.flow();
    const rawPeak = Math.max(0, ...rows.map((r) => Math.max(r.receivedQuantity, r.issuedQuantity)));
    if (rawPeak <= 0) return 100;
    const magnitude = Math.pow(10, Math.floor(Math.log10(rawPeak)));
    return Math.ceil(rawPeak / magnitude) * magnitude;
  });

  readonly yAxisTicks = computed(() => {
    const max = this.flowMax();
    return [max, Math.round(max * 0.66), Math.round(max * 0.33), 0];
  });

  // ------------------------------------------------------------------ dòng sự kiện gộp

  readonly feed = computed<FeedRow[]>(() => {
    const activities = (this.data()?.recentActivities ?? []).map<FeedRow>((a) => ({
      key: `act-${a.id}`,
      tone: a.tone,
      text: `${a.actorName} — ${a.description}`,
      at: a.at,
      route: a.route,
    }));

    const alerts = this.alerts().map<FeedRow>((a) => ({
      key: `alert-${a.id}`,
      tone: a.severity,
      text: a.detail ? `${a.title} — ${a.detail}` : a.title,
      at: a.at,
      route: a.route,
    }));

    return [...activities, ...alerts].sort((x, y) => this.ms(y.at) - this.ms(x.at)).slice(0, 9);
  });

  constructor() {
    this.load();
  }

  // ------------------------------------------------------------------ hành động

  selectDays(days: number): void {
    if (this.selectedDays() === days) return;
    this.selectedDays.set(days);
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.dashboard.get(this.selectedDays()).subscribe({
      next: (data) => {
        this.data.set(data);
        this.loading.set(false);
      },
      error: (error) => {
        this.notifications.error(toApiError(error).message);
        this.loading.set(false);
      },
    });
  }

  navigate(route: string | null): void {
    if (!route) return;
    if (route === '#low-stock') {
      this.scrollToLowStock();
      return;
    }
    void this.router.navigateByUrl(route);
  }

  navigateAlert(alert: DashboardAlert): void {
    this.navigate(alert.route);
  }

  scrollToLowStock(): void {
    if (!this.scrollTo('low-stock-section')) {
      void this.router.navigateByUrl('/inventory');
    }
  }

  /** Cuộn tới một khối trong trang; trả về false nếu không tìm thấy. */
  scrollTo(id: string): boolean {
    const el = document.getElementById(id);
    if (!el) return false;
    el.scrollIntoView({ behavior: 'smooth', block: 'start' });
    return true;
  }

  // ------------------------------------------------------------------ định dạng

  formatStat(stat: DashboardStat): string {
    if (stat.format === 'currency') {
      return this.formatCompact(stat.value);
    }
    return new Intl.NumberFormat('en-US').format(stat.value);
  }

  /** Đơn vị đi kèm con số lớn của thẻ KPI, ví dụ "VND" hay "SKUs". */
  statUnit(stat: DashboardStat): string | null {
    if (stat.format === 'currency') return 'VND';
    if (stat.key === 'lowStock') return 'SKUs';
    return null;
  }

  money(value: number): string {
    return new Intl.NumberFormat('en-US').format(Math.round(value));
  }

  formatCompact(value: number): string {
    if (value >= 1_000_000_000) return `${(value / 1_000_000_000).toFixed(2).replace(/\.00$/, '')}B`;
    if (value >= 1_000_000) return `${(value / 1_000_000).toFixed(1).replace(/\.0$/, '')}M`;
    if (value >= 1_000) return `${(value / 1_000).toFixed(1).replace(/\.0$/, '')}K`;
    return `${Math.round(value)}`;
  }

  formatMonthShort(month: number, year: number): string {
    return `${String(month).padStart(2, '0')}/${String(year).slice(-2)}`;
  }

  barHeight(value: number): string {
    if (value <= 0) return '3px';
    const pct = Math.max(4, Math.round((value / this.flowMax()) * 100));
    return `${pct}%`;
  }

  usedPercent(b: DashboardBudget): number {
    if (b.allocatedAmount <= 0) return 0;
    return Math.min(100, Math.round((b.usedAmount / b.allocatedAmount) * 1000) / 10);
  }

  reservedPercent(b: DashboardBudget): number {
    if (b.allocatedAmount <= 0) return 0;
    const used = this.usedPercent(b);
    const res = Math.round((b.reservedAmount / b.allocatedAmount) * 1000) / 10;
    return Math.max(0, Math.min(100 - used, res));
  }

  budgetTone(percent: number): string {
    if (percent >= 85) return 'budget--danger';
    if (percent >= 65) return 'budget--warn';
    if (percent >= 35) return 'budget--primary';
    return 'budget--emerald';
  }

  stockRatio(onHand: number, minStock: number): number {
    if (minStock <= 0) return 100;
    return Math.max(4, Math.min(100, Math.round((onHand / minStock) * 100)));
  }

  relativeTime(iso: string): string {
    const diffMin = Math.max(0, Math.floor((Date.now() - this.ms(iso)) / 60_000));
    if (diffMin < 1) return 'just now';
    if (diffMin < 60) return `${diffMin}m`;
    const diffHrs = Math.floor(diffMin / 60);
    if (diffHrs < 24) return `${diffHrs}h ${diffMin % 60}m`;
    const diffDays = Math.floor(diffHrs / 24);
    if (diffDays < 30) return `${diffDays}d ${diffHrs % 24}h`;
    return new Intl.DateTimeFormat('en-US', { day: '2-digit', month: 'short' }).format(
      new Date(iso),
    );
  }

  /** Như relativeTime nhưng đọc được trong câu, ví dụ "2h 15m ago". */
  relativeAgo(iso: string): string {
    const label = this.relativeTime(iso);
    return label === 'just now' ? label : `${label} ago`;
  }

  hoursSince(iso: string): number {
    return (Date.now() - this.ms(iso)) / 3_600_000;
  }

  minutesUntil(iso: string): number {
    return (this.ms(iso) - Date.now()) / 60_000;
  }

  /** Nhãn hạn giữ phiên lấy hàng, ví dụ "28m left" hoặc "expired". */
  holdLabel(dueAt: string | null): string {
    if (!dueAt) return '—';
    const mins = Math.round(this.minutesUntil(dueAt));
    if (mins <= 0) return 'expired';
    if (mins < 60) return `${mins}m left`;
    return `${Math.floor(mins / 60)}h ${mins % 60}m left`;
  }

  holdTone(dueAt: string | null): 'late' | 'warn' | 'calm' {
    if (!dueAt) return 'calm';
    const mins = this.minutesUntil(dueAt);
    if (mins <= 0) return 'late';
    if (mins <= PICKING_EXPIRY_MINUTES) return 'warn';
    return 'calm';
  }

  // ------------------------------------------------------------------ nội bộ

  private tabAllowed(tab: QueueTab): boolean {
    if (tab === 'approvals') return this.canViewApprovals();
    if (tab === 'picking') return this.canViewPicking();
    return true;
  }

  private cardsFor(keys: readonly string[]): StatCard[] {
    const stats = this.data()?.stats ?? [];
    return keys
      .map((key) => stats.find((s) => s.key === key))
      .filter((s): s is DashboardStat => !!s)
      .map((stat) => this.toCard(stat));
  }

  private toCard(stat: DashboardStat): StatCard {
    const meta = STAT_META[stat.key];
    const allowed = !meta?.roles || this.auth.hasAnyRole(meta.roles);
    const chip = this.chipFor(stat.key);
    // API bỏ hẳn trường khi không có xu hướng, nên giá trị tới nơi là undefined
    // chứ không phải null; không chuẩn hoá thì template hiện "↓ NaN%".
    const trend =
      typeof stat.trendPercent === 'number' && Number.isFinite(stat.trendPercent)
        ? stat.trendPercent
        : null;

    return {
      ...stat,
      trendPercent: trend,
      icon: meta?.icon ?? 'insights',
      tone: meta?.tone ?? 'blue',
      route: allowed ? (meta?.route ?? null) : null,
      chipText: chip?.text ?? null,
      chipTone: chip?.tone ?? null,
    };
  }

  /** Chip mức khẩn hiện cạnh con số lớn của thẻ KPI. */
  private chipFor(key: string): { text: string; tone: 'danger' | 'warning' } | null {
    if (key === 'pendingApprovals') {
      const n = this.overdueApprovals();
      return n > 0 ? { text: `${n} overdue`, tone: 'danger' } : null;
    }
    if (key === 'activePicking') {
      const n = this.expiringPicking();
      return n > 0 ? { text: `${n} expiring`, tone: 'warning' } : null;
    }
    if (key === 'lowStock') {
      const n = this.outOfStockCount();
      return n > 0 ? { text: `${n} at zero`, tone: 'danger' } : null;
    }
    return null;
  }

  private coverageRatio(onHand: number, minStock: number): number {
    return minStock <= 0 ? Number.MAX_SAFE_INTEGER : onHand / minStock;
  }

  private ms(iso: string): number {
    return new Date(iso).getTime();
  }

  /** Phiếu không có hạn giữ xếp xuống cuối danh sách. */
  private dueMs(dueAt: string | null): number {
    return dueAt ? this.ms(dueAt) : Number.MAX_SAFE_INTEGER;
  }
}
