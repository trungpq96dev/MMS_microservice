/**
 * Những màn hình đã có service đứng sau ở bản microservice. Menu chỉ hiện các
 * mục này; chuyển thêm một phần thì thêm route của nó vào đây.
 */
export const MigratedRoutes: readonly string[] = [
  '/dashboard',
  '/issue-requests',
  '/issue-requests/approval-rules',
  '/picking/desktop',
  '/picking/tablet',
  '/barcode-picking',
  '/inbound/monthly-plan',
  '/inbound-requests',
  '/receiving/tablet',
  '/barcode-receiving',
  '/stock/outbound',
  '/stock/inbound',
  '/inventory',
  '/inventory/alerts',
  '/budget-check',
  '/budgets',
  '/sap',
  '/emails',
  '/audit-logs',
  '/materials',
  '/master/categories',
  '/master/uoms',
  '/shortage-reasons',
  '/master/suppliers',
  '/warehouses',
  '/departments',
  '/system/users',
  '/system/roles',
];

/** Import/Export Excel danh mục nằm ở Phase 5. */
export const MasterExcelMigrated = false;

/** API sinh ảnh QR nằm ở Warehouse service. */
export const QrMigrated = true;
