import { BreakpointObserver } from '@angular/cdk/layout';
import { Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { RouteRoles } from '../../core/auth/role-permissions';
import { MigratedRoutes } from '../../core/migration/migrated-features';
import { RoleLabels } from '../../core/models/auth.models';

interface NavItem {
  label: string;
  icon: string;
  route: string;
  /** Dynamic Menu.* permission in dbo.RolePermissions. */
  permission?: string;
  /** Role-based fallback when older sessions have not loaded the permissions array. */
  roles?: readonly string[];
}

interface NavGroup {
  key: string;
  title: string;
  icon: string;
  items: NavItem[];
}

/**
 * Shared shell layout: sidebar grouped dynamically by the Role Permission Matrix (Menu.*).
 * Users & Roles belong under System; Approval Matrix belongs under Outbound.
 */
@Component({
  selector: 'app-admin-layout',
  imports: [
    RouterOutlet,
    RouterLink,
    MatSidenavModule,
    MatToolbarModule,
    MatIconModule,
    MatButtonModule,
    MatMenuModule,
    MatDividerModule,
    MatTooltipModule,
  ],
  templateUrl: './admin-layout.html',
  styleUrl: './admin-layout.scss',
})
export class AdminLayout {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly user = this.auth.user;
  readonly sidenavOpened = signal(true);

  /**
   * Máy quét cầm tay / điện thoại (dưới 768px): menu không còn chỗ đứng cạnh
   * nội dung nên chuyển sang dạng trượt đè lên, mặc định đóng, bấm mục thì tự
   * đóng. Tablet 8-10 inch (768px trở lên) vẫn giữ menu cố định bên trái.
   */
  readonly isHandset = toSignal(
    inject(BreakpointObserver)
      .observe('(max-width: 767px)')
      .pipe(map((state) => state.matches)),
    { initialValue: typeof window !== 'undefined' && window.innerWidth < 768 },
  );

  private readonly collapsedGroups = signal<Record<string, boolean>>({});

  readonly overviewItem: NavItem = {
    label: 'Dashboard',
    icon: 'home',
    route: '/dashboard',
    permission: 'Menu.Dashboard',
  };

  private readonly navGroups: NavGroup[] = [
    {
      key: 'outbound',
      title: 'Outbound',
      icon: 'outbox',
      items: [
        {
          label: 'Issue Requests',
          icon: 'send',
          route: '/issue-requests',
          permission: 'Menu.IssueRequests',
        },
        {
          label: 'Approval Matrix',
          icon: 'rule_folder',
          route: '/issue-requests/approval-rules',
          permission: 'Menu.ApprovalMatrix',
          roles: RouteRoles.ApprovalMatrix,
        },
        // Ba lối lấy hàng, chọn theo chỗ đứng chứ không theo việc: PC ở bàn
        // (gõ số, lối chính), Tablet ở kệ hàng, Barcode cho máy quét cầm tay.
        // PC đứng trước vì phần lớn người mở menu này đang ngồi trước máy tính.
        {
          label: 'Picking (PC)',
          icon: 'computer',
          route: '/picking/desktop',
          permission: 'Menu.Picking',
          roles: RouteRoles.WarehouseOps,
        },
        {
          label: 'Picking (Tablet)',
          icon: 'tablet_android',
          route: '/picking/tablet',
          permission: 'Menu.Picking',
          roles: RouteRoles.WarehouseOps,
        },
        {
          label: 'Barcode Picking',
          icon: 'smartphone',
          route: '/barcode-picking',
          permission: 'Menu.Picking',
          roles: RouteRoles.WarehouseOps,
        },
        {
          label: 'Outbound Stock',
          icon: 'output',
          route: '/stock/outbound',
          permission: 'Menu.OutboundStock',
          roles: RouteRoles.StockMovements,
        },
      ],
    },
    {
      key: 'inbound',
      title: 'Inbound',
      icon: 'move_to_inbox',
      items: [
        {
          label: 'Monthly Plan',
          icon: 'calendar_month',
          route: '/inbound/monthly-plan',
          permission: 'Menu.PoMonth',
          roles: RouteRoles.PurchaseOrdersRead,
        },
        {
          label: 'Inbound Orders',
          icon: 'assignment_returned',
          route: '/inbound-requests',
          permission: 'Menu.InboundRequests',
        },
        {
          label: 'Receiving (Tablet)',
          icon: 'tablet_android',
          route: '/receiving/tablet',
          permission: 'Menu.PoReceiving',
          roles: RouteRoles.WarehouseOps,
        },
        {
          label: 'Barcode Receiving',
          icon: 'smartphone',
          route: '/barcode-receiving',
          permission: 'Menu.PoReceiving',
          roles: RouteRoles.WarehouseOps,
        },
        {
          label: 'IQC Queue',
          icon: 'fact_check',
          route: '/inbound/iqc',
          permission: 'Menu.Iqc',
          roles: RouteRoles.WarehouseOps,
        },
        {
          label: 'Put-away',
          icon: 'shelves',
          route: '/inbound/putaway',
          permission: 'Menu.PutAway',
          roles: RouteRoles.WarehouseOps,
        },
        {
          label: 'Vendor Returns (RTV)',
          icon: 'assignment_return',
          route: '/inbound/vendor-returns',
          permission: 'Menu.VendorReturns',
          roles: RouteRoles.WarehouseOps,
        },
        {
          label: 'Inbound Stock',
          icon: 'input',
          route: '/stock/inbound',
          permission: 'Menu.InboundStock',
          roles: RouteRoles.StockMovements,
        },
      ],
    },
    {
      key: 'warehouse',
      title: 'Warehouse',
      icon: 'warehouse',
      items: [
        {
          label: 'Inventory',
          icon: 'dns',
          route: '/inventory',
          permission: 'Menu.Inventory',
        },
        {
          label: 'Expiry & Aging Alerts',
          icon: 'schedule',
          route: '/inventory/alerts',
          permission: 'Menu.Inventory',
        },
        {
          label: 'Cycle Count / Stocktake',
          icon: 'inventory',
          route: '/warehouse/stocktakes',
          permission: 'Menu.Stocktake',
        },
      ],
    },
    {
      key: 'master',
      title: 'Master Data',
      icon: 'dataset',
      items: [
        {
          label: 'Materials',
          icon: 'inventory_2',
          route: '/materials',
          permission: 'Menu.Materials',
        },
        {
          label: 'Categories',
          icon: 'folder_open',
          route: '/master/categories',
          permission: 'Menu.Categories',
          roles: RouteRoles.MasterCatalog,
        },
        {
          label: 'Units of Measure',
          icon: 'straighten',
          route: '/master/uoms',
          permission: 'Menu.Uoms',
          roles: RouteRoles.MasterCatalog,
        },
        {
          label: 'Lookup',
          icon: 'rule',
          route: '/shortage-reasons',
          permission: 'Menu.ShortageReasons',
          roles: RouteRoles.MasterCatalog,
        },
        {
          label: 'Suppliers',
          icon: 'business',
          route: '/master/suppliers',
          permission: 'Menu.Suppliers',
          roles: RouteRoles.Suppliers,
        },
        {
          label: 'Warehouses',
          icon: 'storefront',
          route: '/warehouses',
          permission: 'Menu.Warehouses',
          roles: RouteRoles.Warehouses,
        },
        {
          label: 'Departments',
          icon: 'groups',
          route: '/departments',
          permission: 'Menu.Departments',
          roles: RouteRoles.Departments,
        },
      ],
    },
    {
      key: 'budget',
      title: 'Budget & WBS',
      icon: 'account_balance_wallet',
      items: [
        {
          label: 'Budget & WBS Check',
          icon: 'fact_check',
          route: '/budget-check',
        },
        {
          label: 'Department Budgets',
          icon: 'account_balance',
          route: '/budgets',
          permission: 'Menu.Budgets',
          roles: RouteRoles.Budgets,
        },
      ],
    },
    {
      key: 'system',
      title: 'System',
      icon: 'settings',
      items: [
        {
          label: 'Users',
          icon: 'manage_accounts',
          route: '/system/users',
          permission: 'Menu.Users',
          roles: RouteRoles.UserManage,
        },
        {
          label: 'Roles & Permissions',
          icon: 'admin_panel_settings',
          route: '/system/roles',
          permission: 'Menu.Roles',
          roles: RouteRoles.UserManage,
        },
        {
          label: 'SAP Reconciliation',
          icon: 'sync_alt',
          route: '/sap',
          permission: 'Menu.Sap',
          roles: RouteRoles.Sap,
        },
        {
          label: 'Email Queue',
          icon: 'mail_outline',
          route: '/emails',
          permission: 'Menu.Emails',
          roles: RouteRoles.Operations,
        },
        {
          label: 'Audit Logs',
          icon: 'policy',
          route: '/audit-logs',
          permission: 'Menu.AuditLogs',
          roles: RouteRoles.Operations,
        },
      ],
    },
  ];

  /** URL hiện tại, bỏ query và fragment. */
  private readonly currentUrl = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects.split('?')[0].split('#')[0]),
    ),
    { initialValue: this.router.url.split('?')[0].split('#')[0] },
  );

  /**
   * Chỉ một mục menu được sáng: chọn route khớp sâu nhất với URL hiện tại.
   * routerLinkActive mặc định khớp theo tiền tố nên /receiving sáng cùng lúc
   * với /receiving/receipts; so sánh độ dài để lấy mục cụ thể nhất.
   */
  private readonly activeRoute = computed(() => {
    const url = this.currentUrl();
    const routes = [
      this.overviewItem.route,
      ...this.navGroups.flatMap((group) => group.items.map((item) => item.route)),
    ];
    let best = '';
    for (const route of routes) {
      const matched = url === route || url.startsWith(`${route}/`);
      if (matched && route.length > best.length) {
        best = route;
      }
    }
    return best;
  });

  constructor() {
    this.auth.refreshMe();
    // Đổi cỡ màn hình (xoay máy, kéo cửa sổ): handset thì đóng menu, rộng ra thì mở lại.
    effect(() => this.sidenavOpened.set(!this.isHandset()));
  }

  readonly visibleGroups = computed(() => {
    const loaded = this.auth.hasPermissionsLoaded();
    return this.navGroups
      .map((group) => ({
        ...group,
        items: group.items.filter((item) => {
          if (!MigratedRoutes.includes(item.route)) {
            return false;
          }
          if (loaded && item.permission) {
            return this.auth.hasPermission(item.permission);
          }
          return !item.roles || this.auth.hasAnyRole(item.roles);
        }),
      }))
      .filter((group) => group.items.length > 0);
  });

  readonly roleLabels = computed(() =>
    (this.user()?.roles ?? []).map((role) => RoleLabels[role] ?? role).join(', '),
  );

  readonly initials = computed(() => {
    const name = this.user()?.fullName?.trim();
    if (!name) {
      return '?';
    }
    const parts = name.split(/\s+/);
    return (parts[parts.length - 1][0] ?? '?').toUpperCase();
  });

  isActive(route: string): boolean {
    return this.activeRoute() === route;
  }

  isGroupOpen(key: string): boolean {
    return !this.collapsedGroups()[key];
  }

  toggleGroup(key: string): void {
    this.collapsedGroups.update((state) => ({
      ...state,
      [key]: !state[key],
    }));
  }

  toggleSidenav(): void {
    this.sidenavOpened.update((open) => !open);
  }

  /** Bấm một mục menu trên handset: đóng menu để lộ màn hình vừa chọn. */
  onNavigate(): void {
    if (this.isHandset()) {
      this.sidenavOpened.set(false);
    }
  }

  logout(): void {
    this.auth.logout();
  }
}
