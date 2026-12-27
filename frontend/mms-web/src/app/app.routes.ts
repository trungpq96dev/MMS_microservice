import { Routes } from '@angular/router';
import { authGuard, permissionGuard } from './core/auth/auth.guard';
import { RouteRoles } from './core/auth/role-permissions';

export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./features/login/login').then((m) => m.LoginPage),
    title: 'Sign In · MMS GPS Demo',
  },
  {
    // Link riêng cho máy quét cầm tay: cùng nghiệp vụ, cùng quyền với màn trong
    // menu, nhưng vỏ không có menu hay sidebar và mỗi vật tư là một thẻ chữ to.
    // Đưa URL này cho máy quét thay vì /picking hay /receiving.
    //
    // Không có màn chọn phiếu riêng: vào là ô quét mã phiếu, quét xong đi thẳng
    // sang quét vật tư. Người cầm máy quét không chọn phiếu bằng cách lướt danh
    // sách, họ quét cái tem đang cầm trên tay.
    path: 'barcode-picking',
    loadComponent: () =>
      import('./layouts/barcode-layout/barcode-layout').then((m) => m.BarcodeLayout),
    canActivate: [authGuard],
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./features/outbound/barcode-picking/barcode-picking-board').then((m) => m.BarcodePickingBoardPage),
        canActivate: [permissionGuard(['Menu.Picking', 'Picking.Operate'], RouteRoles.WarehouseOps)],
        title: 'Barcode Picking · MMS',
      },
      {
        path: ':id',
        loadComponent: () =>
          import('./features/outbound/barcode-picking/barcode-picking-board').then((m) => m.BarcodePickingBoardPage),
        canActivate: [permissionGuard(['Picking.Operate'], RouteRoles.WarehouseOps)],
        title: 'Barcode Picking · MMS',
      },
    ],
  },
  {
    path: 'barcode-receiving',
    loadComponent: () =>
      import('./layouts/barcode-layout/barcode-layout').then((m) => m.BarcodeLayout),
    canActivate: [authGuard],
    children: [
      {
        // Như bên picking: vào thẳng ô quét mã đơn, không qua danh sách.
        path: '',
        loadComponent: () =>
          import('./features/inbound/barcode-receiving/barcode-receiving-board').then(
            (m) => m.BarcodeReceivingBoardPage,
          ),
        canActivate: [permissionGuard(['Menu.PoReceiving', 'PoReceiving.Operate'], RouteRoles.WarehouseOps)],
        title: 'Barcode Receiving · MMS',
      },
      {
        path: ':id',
        loadComponent: () =>
          import('./features/inbound/barcode-receiving/barcode-receiving-board').then(
            (m) => m.BarcodeReceivingBoardPage,
          ),
        canActivate: [permissionGuard(['PoReceiving.Operate'], RouteRoles.WarehouseOps)],
        title: 'Barcode Receiving · MMS',
      },
    ],
  },
  {
    // Tablet ở kệ hàng: vỏ không menu, bảng chiếm trọn màn. Nhập tay số lượng,
    // không quét — quét là việc của /barcode-picking và màn PC.
    path: 'picking/tablet',
    loadComponent: () =>
      import('./layouts/tablet-layout/tablet-layout').then((m) => m.TabletLayout),
    canActivate: [authGuard],
    children: [
      // Không có màn chọn phiếu riêng: vào thẳng bảng, phiếu chọn ở combobox
      // đầu màn và mặc định chưa chọn gì.
      {
        path: '',
        loadComponent: () =>
          import('./features/outbound/picking-tablet/picking-tablet-board').then((m) => m.PickingTabletBoardPage),
        canActivate: [permissionGuard(['Menu.Picking', 'Picking.Operate'], RouteRoles.WarehouseOps)],
        title: 'Picking (Tablet) · MMS',
      },
      {
        path: ':id',
        loadComponent: () =>
          import('./features/outbound/picking-tablet/picking-tablet-board').then((m) => m.PickingTabletBoardPage),
        canActivate: [permissionGuard(['Picking.Operate'], RouteRoles.WarehouseOps)],
        title: 'Picking (Tablet) · MMS',
      },
    ],
  },
  {
    path: 'receiving/tablet',
    loadComponent: () =>
      import('./layouts/tablet-layout/tablet-layout').then((m) => m.TabletLayout),
    canActivate: [authGuard],
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./features/inbound/receiving-tablet/receiving-tablet-board').then((m) => m.ReceivingTabletBoardPage),
        canActivate: [permissionGuard(['Menu.PoReceiving', 'PoReceiving.Operate'], RouteRoles.WarehouseOps)],
        title: 'Receiving (Tablet) · MMS',
      },
      {
        path: ':id',
        loadComponent: () =>
          import('./features/inbound/receiving-tablet/receiving-tablet-board').then((m) => m.ReceivingTabletBoardPage),
        canActivate: [permissionGuard(['PoReceiving.Operate'], RouteRoles.WarehouseOps)],
        title: 'Receiving (Tablet) · MMS',
      },
    ],
  },
  {
    path: '',
    loadComponent: () =>
      import('./layouts/admin-layout/admin-layout').then((m) => m.AdminLayout),
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      {
        path: 'dashboard',
        loadComponent: () =>
          import('./features/dashboard/dashboard').then((m) => m.DashboardPage),
        title: 'Dashboard · MMS',
      },
      {
        path: 'materials',
        loadComponent: () =>
          import('./features/master-data/materials/material-list').then((m) => m.MaterialListPage),
        canActivate: [permissionGuard(['Menu.Materials', 'Materials.View'])],
        title: 'Materials · MMS',
      },
      {
        path: 'categories',
        loadComponent: () =>
          import('./features/master-data/categories/category-list').then((m) => m.CategoryListPage),
        canActivate: [permissionGuard(['Menu.Categories', 'Categories.View'], RouteRoles.MasterCatalog)],
        title: 'Categories · MMS',
      },
      {
        path: 'uoms',
        loadComponent: () =>
          import('./features/master-data/uoms/uom-list').then((m) => m.UomListPage),
        canActivate: [permissionGuard(['Menu.Uoms', 'Uoms.View'], RouteRoles.MasterCatalog)],
        title: 'Units of Measure · MMS',
      },
      {
        path: 'suppliers',
        loadComponent: () =>
          import('./features/master-data/suppliers/supplier-list').then((m) => m.SupplierListPage),
        canActivate: [permissionGuard(['Menu.Suppliers', 'Suppliers.View'], RouteRoles.Suppliers)],
        title: 'Suppliers · MMS',
      },
      {
        path: 'shortage-reasons',
        loadComponent: () =>
          import('./features/master-data/lookup/shortage-reason-list').then(
            (m) => m.ShortageReasonListPage,
          ),
        canActivate: [
          permissionGuard(['Menu.ShortageReasons', 'ShortageReasons.View'], RouteRoles.MasterCatalog),
        ],
        title: 'Lookup · MMS',
      },
      {
        path: 'warehouses',
        loadComponent: () =>
          import('./features/master-data/warehouses/warehouse-list').then((m) => m.WarehouseListPage),
        canActivate: [permissionGuard(['Menu.Warehouses', 'Warehouses.View'], RouteRoles.Warehouses)],
        title: 'Warehouses · MMS',
      },
      {
        path: 'departments',
        loadComponent: () =>
          import('./features/master-data/departments/department-list').then((m) => m.DepartmentListPage),
        canActivate: [permissionGuard(['Menu.Departments', 'Departments.View'], RouteRoles.Departments)],
        title: 'Departments · MMS',
      },

      // --- System -> Users & Roles (primary routes + backwards-compatible aliases) ---
      {
        path: 'system/users',
        loadComponent: () =>
          import('./features/system/users/user-list').then((m) => m.UserListPage),
        canActivate: [permissionGuard(['Menu.Users', 'Users.View'], RouteRoles.UserManage)],
        title: 'User Management · MMS',
      },
      {
        path: 'system/roles',
        loadComponent: () =>
          import('./features/system/roles/role-list').then((m) => m.RoleListPage),
        canActivate: [permissionGuard(['Menu.Roles', 'Roles.View'], RouteRoles.UserManage)],
        title: 'Roles & Permissions · MMS',
      },
      { path: 'users', redirectTo: 'system/users', pathMatch: 'full' },
      { path: 'roles', redirectTo: 'system/roles', pathMatch: 'full' },
      { path: 'master/users', redirectTo: 'system/users', pathMatch: 'full' },
      { path: 'master/roles', redirectTo: 'system/roles', pathMatch: 'full' },

      // Đường dẫn cũ /master/* chỉ còn chuyển hướng (sơ đồ v2.2 §2).
      { path: 'master/suppliers', redirectTo: 'suppliers', pathMatch: 'full' },
      { path: 'master/categories', redirectTo: 'categories', pathMatch: 'full' },
      { path: 'master/uoms', redirectTo: 'uoms', pathMatch: 'full' },
      { path: 'master/shortage-reasons', redirectTo: 'shortage-reasons', pathMatch: 'full' },

      // --- Outbound ---
      {
        path: 'issue-requests',
        loadComponent: () =>
          import('./features/outbound/issue-requests/issue-request-list').then(
            (m) => m.IssueRequestListPage,
          ),
        canActivate: [permissionGuard(['Menu.IssueRequests', 'IssueRequests.View'])],
        title: 'Issue Requests · MMS',
      },
      {
        // Placed before ':id' so 'new' and 'approval-rules' are not matched as an id.
        path: 'issue-requests/new',
        loadComponent: () =>
          import('./features/outbound/issue-requests/issue-request-form').then(
            (m) => m.IssueRequestFormPage,
          ),
        canActivate: [permissionGuard(['IssueRequests.Create'], RouteRoles.IssueRequestCreate)],
        title: 'New Issue Request · MMS',
      },
      {
        path: 'issue-requests/approval-rules',
        loadComponent: () =>
          import('./features/outbound/approval-matrix/approval-matrix-page').then(
            (m) => m.ApprovalMatrixPage,
          ),
        canActivate: [permissionGuard(['Menu.ApprovalMatrix', 'ApprovalMatrix.View'], RouteRoles.ApprovalMatrix)],
        title: 'Issue Approval Matrix · MMS',
      },
      {
        path: 'issue-requests/:id',
        loadComponent: () =>
          import('./features/outbound/issue-requests/issue-request-detail').then(
            (m) => m.IssueRequestDetailPage,
          ),
        title: 'Issue Request Details · MMS',
      },
      {
        // Hàng chờ duyệt đã gộp vào màn Issue Requests (thanh duyệt bám phiếu đang chọn).
        // Giữ lối cũ để link/bookmark và thông báo cũ không gãy.
        path: 'approvals',
        redirectTo: 'issue-requests',
        pathMatch: 'full',
      },
      // Mỗi thiết bị một lối vào, không có màn "tự co": /picking/desktop (bàn
      // làm việc, gõ số), /picking/tablet (ở kệ hàng, bàn phím số) và
      // /barcode-picking (máy quét cầm tay). Lối có chữ đặt trước /:id.
      //
      // /picking và /picking/:id là lối cũ: giữ lại dưới dạng chuyển hướng về
      // màn PC để link, bookmark và thông báo cũ không gãy.
      {
        path: 'picking',
        redirectTo: 'picking/desktop',
        pathMatch: 'full',
      },
      {
        // PC mở bằng danh sách phiếu kiểu master, không phải ô quét: máy tính
        // văn phòng kho không có đầu đọc, và nhìn cả danh sách tiện hơn.
        path: 'picking/desktop',
        loadComponent: () =>
          import('./features/outbound/picking-pc/picking-desktop-home').then((m) => m.PickingDesktopHomePage),
        canActivate: [permissionGuard(['Menu.Picking', 'Picking.Operate'], RouteRoles.WarehouseOps)],
        title: 'Picking (PC) · MMS',
      },
      {
        path: 'picking/desktop/:id',
        loadComponent: () =>
          import('./features/outbound/picking-pc/picking-board').then((m) => m.PickingBoardPage),
        canActivate: [permissionGuard(['Picking.Operate'], RouteRoles.WarehouseOps)],
        title: 'Picking (PC) · MMS',
      },
      {
        path: 'picking/:id',
        redirectTo: 'picking/desktop/:id',
      },

      // --- Purchasing (legacy routes kept, hidden from Sidebar) ---
      {
        path: 'inbound/monthly-plan',
        loadComponent: () =>
          import('./features/inbound/monthly-plan/po-month-page').then((m) => m.PoMonthPage),
        canActivate: [permissionGuard(['Menu.PoMonth', 'PoMonth.View'], RouteRoles.PurchaseOrdersRead)],
        title: 'Monthly Plan · MMS',
      },
      {
        path: 'po-month',
        redirectTo: '/inbound/monthly-plan',
        pathMatch: 'full',
      },
      {
        path: 'purchase-requests',
        loadComponent: () =>
          import('./features/purchasing/purchase-requests/purchase-request-page').then(
            (m) => m.PurchaseRequestPage,
          ),
        canActivate: [permissionGuard(['Menu.PurchaseRequests', 'PurchaseRequests.View'], RouteRoles.PurchaseOrdersRead)],
        title: 'Purchase Requests (PR) · MMS',
      },
      {
        path: 'purchase-orders/new',
        loadComponent: () =>
          import('./features/purchasing/purchase-orders/purchase-order-form').then(
            (m) => m.PurchaseOrderFormPage,
          ),
        canActivate: [permissionGuard(['PurchaseOrders.Create'], RouteRoles.PurchaseOrdersWrite)],
        title: 'New Purchase Order · MMS',
      },
      {
        path: 'purchase-orders/:id/edit',
        loadComponent: () =>
          import('./features/purchasing/purchase-orders/purchase-order-form').then(
            (m) => m.PurchaseOrderFormPage,
          ),
        canActivate: [permissionGuard(['PurchaseOrders.Create'], RouteRoles.PurchaseOrdersWrite)],
        title: 'Edit Purchase Order · MMS',
      },
      {
        path: 'purchase-orders',
        loadComponent: () =>
          import('./features/purchasing/purchase-orders/purchase-order-list').then(
            (m) => m.PurchaseOrderListPage,
          ),
        canActivate: [permissionGuard(['Menu.PurchaseOrders', 'PurchaseOrders.View'], RouteRoles.PurchaseOrdersRead)],
        title: 'Purchase Orders · MMS',
      },
      {
        path: 'purchase-orders/:id',
        loadComponent: () =>
          import('./features/purchasing/purchase-orders/purchase-order-detail').then(
            (m) => m.PurchaseOrderDetailPage,
          ),
        canActivate: [permissionGuard(['Menu.PurchaseOrders', 'PurchaseOrders.View'], RouteRoles.PurchaseOrdersRead)],
        title: 'Purchase Order Details · MMS',
      },

      // --- Inbound ---
      {
        path: 'inbound/iqc',
        loadComponent: () =>
          import('./features/inbound/iqc-queue/iqc-page').then((m) => m.IqcPage),
        canActivate: [permissionGuard(['Menu.Iqc', 'Iqc.Inspect'], RouteRoles.WarehouseOps)],
        title: 'IQC Queue · MMS',
      },
      {
        path: 'inbound/putaway',
        loadComponent: () =>
          import('./features/inbound/putaway/putaway-page').then((m) => m.PutAwayPage),
        canActivate: [permissionGuard(['Menu.PutAway', 'PutAway.Operate'], RouteRoles.WarehouseOps)],
        title: 'Put-away Tasks · MMS',
      },
      {
        path: 'inbound/vendor-returns',
        loadComponent: () =>
          import('./features/inbound/vendor-returns/vendor-returns-page').then((m) => m.VendorReturnsPage),
        canActivate: [permissionGuard(['Menu.VendorReturns', 'VendorReturns.Create'], RouteRoles.WarehouseOps)],
        title: 'Vendor Returns (RTV) · MMS',
      },
      {
        path: 'inbound-requests',
        loadComponent: () =>
          import('./features/inbound/inbound-orders/inbound-request-page').then(
            (m) => m.InboundRequestPage,
          ),
        canActivate: [permissionGuard(['Menu.InboundRequests', 'InboundRequests.View'])],
        title: 'Inbound Requests · MMS',
      },
      {
        path: 'receiving/receipts',
        redirectTo: '/inbound-requests',
        pathMatch: 'full',
      },
      {
        path: 'receiving',
        redirectTo: '/barcode-receiving',
        pathMatch: 'full',
      },
      {
        path: 'receiving/:id',
        redirectTo: '/barcode-receiving/:id',
        pathMatch: 'full',
      },

      // --- Warehouse ---
      {
        path: 'inventory',
        loadComponent: () =>
          import('./features/warehouse/inventory/inventory-page').then((m) => m.InventoryPage),
        canActivate: [permissionGuard(['Menu.Inventory', 'Inventory.View'])],
        title: 'Inventory · MMS',
      },
      {
        path: 'inventory/alerts',
        loadComponent: () =>
          import('./features/warehouse/alerts/inventory-alerts-page').then((m) => m.InventoryAlertsPage),
        canActivate: [permissionGuard(['Menu.Inventory', 'Inventory.View'])],
        title: 'Expiry & Aging Alerts · MMS',
      },
      {
        path: 'warehouse/stocktakes',
        loadComponent: () =>
          import('./features/warehouse/stocktake/stocktake-page').then((m) => m.StocktakePage),
        canActivate: [permissionGuard(['Menu.Stocktake', 'Stocktake.View'])],
        title: 'Cycle Count / Stocktake · MMS',
      },
      {
        path: 'stock/inbound',
        loadComponent: () =>
          import('./features/inbound/inbound-stock/inbound-stock-page').then((m) => m.InboundStockPage),
        canActivate: [permissionGuard(['Menu.InboundStock', 'InboundStock.View'], RouteRoles.StockMovements)],
        title: 'Inbound Stock · MMS',
      },
      {
        path: 'stock/outbound',
        loadComponent: () =>
          import('./features/outbound/outbound-stock/outbound-stock-page').then((m) => m.OutboundStockPage),
        canActivate: [permissionGuard(['Menu.OutboundStock', 'OutboundStock.View'], RouteRoles.StockMovements)],
        title: 'Outbound Stock · MMS',
      },

      // --- System ---
      {
        path: 'budget-check',
        loadComponent: () =>
          import('./features/budget/budget-check/budget-check-page').then((m) => m.BudgetCheckPage),
        title: 'Budget & WBS Check · MMS',
      },
      {
        path: 'budgets',
        loadComponent: () =>
          import('./features/budget/department-budgets/budget-list').then((m) => m.BudgetListPage),
        canActivate: [permissionGuard(['Menu.Budgets', 'Budgets.View'], RouteRoles.Budgets)],
        title: 'Budgets · MMS',
      },
      {
        path: 'emails',
        loadComponent: () =>
          import('./features/system/emails/email-list').then((m) => m.EmailListPage),
        canActivate: [permissionGuard(['Menu.Emails', 'Emails.View'], RouteRoles.Operations)],
        title: 'Email Queue · MMS',
      },
      {
        path: 'sap',
        loadComponent: () => import('./features/system/sap/sap-board').then((m) => m.SapBoardPage),
        canActivate: [permissionGuard(['Menu.Sap', 'Sap.View'], RouteRoles.Sap)],
        title: 'SAP Reconciliation · MMS',
      },
      {
        path: 'audit-logs',
        loadComponent: () =>
          import('./features/system/audit-logs/audit-log-list').then((m) => m.AuditLogListPage),
        canActivate: [permissionGuard(['Menu.AuditLogs', 'AuditLogs.View'], RouteRoles.Operations)],
        title: 'Audit Logs · MMS',
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
