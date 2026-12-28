# 00 — Tổng quan và quy ước chung

Đọc file này trước các file còn lại. Bức tranh lớn nằm ở [kiến trúc](../architecture/SYSTEM_ARCHITECTURE.md).

## 1. Code nằm ở đâu

| Thư mục | Chứa gì |
|---|---|
| `src/Contracts/MMS.Contracts` | Event, sơ đồ ai nghe gì, tên vai trò và tên hành động audit. Thứ duy nhất các service dùng chung về nghiệp vụ |
| `src/BuildingBlocks` | Khung kỹ thuật: transaction, Outbox, Inbox, bảo mật, cache, khóa, audit, Excel |
| `src/Services/<Tên>` | Một service, chia theo nghiệp vụ; xem [README, mục Cấu trúc code](../../README.md#cấu-trúc-code) |
| `src/Gateway` | Định tuyến YARP |
| `frontend/mms-web` | Angular |
| `tests` | `MMS.IntegrationTests`, `MMS.LoadTest` |

## 2. Quy ước API

- Mọi API vào qua gateway, bắt đầu bằng `/api`. Kênh trực tiếp là `/hubs/picking`.
- Gửi token ở header `Authorization: Bearer`. Thiết bị tự khai mã ở header để ghi audit.
- Ngày giờ trả về là UTC, dạng ISO 8601. Trường null bị bỏ khỏi JSON.
- Danh sách phân trang trả `items`, `page`, `pageSize`, `totalCount`, `totalPages`.
- Sửa dữ liệu có `rowVersion`: gửi lại giá trị đọc lần trước. PO dùng header `If-Match`.

**Lỗi** theo ProblemDetails, có thêm `code` và `traceId`:

```json
{
  "type": "https://mms.demo/errors/budget-insufficient",
  "title": "Business rule violation",
  "status": 422,
  "detail": "Insufficient department budget. ...",
  "code": "BUDGET_INSUFFICIENT",
  "traceId": "...",
  "shortfallAmount": 1500000
}
```

| HTTP | Nghĩa |
|---|---|
| 400 | Dữ liệu gửi lên sai dạng; `errors` liệt kê từng trường |
| 401 | Chưa đăng nhập, token hết hạn hoặc đã thu hồi |
| 403 | Không có quyền, hoặc chứng từ không thuộc phạm vi của bạn |
| 404 | Không có dữ liệu |
| 409 | Người khác vừa thay đổi; tải lại rồi thử lại |
| 422 | Vi phạm quy tắc nghiệp vụ |
| 429 | Đăng nhập quá nhiều lần |
| 501 | API của bản cũ chưa chuyển sang (`NOT_MIGRATED`) |
| 502 | Service phía sau đang dừng |

Giao diện dựa vào `code`, không dựa vào câu chữ.

## 3. Quy ước database

- Mỗi service một database `MMS_<Tên>`. Không service nào đọc database của service khác.
- Thay đổi dữ liệu đi qua `IUnitOfWork.ExecuteInTransactionAsync`. Gọi lồng nhau dùng chung transaction ngoài cùng.
- Transaction bị SQL Server chọn làm nạn nhân deadlock tự chạy lại tối đa 3 lần. Vì vậy **không sửa biến khai báo bên ngoài** lambda.
- Script trong `Database/*.sql` chạy lúc khởi động, theo thứ tự tên. Script đổi nội dung thì chạy lại, nên phải viết để chạy nhiều lần vẫn đúng.
- Bảng `*Replicas` là bản sao, chỉ sửa bằng event.

## 4. Bảng của từng service

<!-- AUTO:BEGIN table-list -->

| Service | Bảng riêng | Bản sao | Hạ tầng |
|---|---|---|---|
| Identity | `Roles`, `Users`, `UserRoles`, `Permissions`, `RolePermissions`, `RefreshTokens`, `AuditLogs`, `MasterImportBatches`, `Stg_MasterUsers`, `Stg_MasterRoles` | `DepartmentReplicas` | `OutboxMessages`, `InboxMessages`, `PublishedSnapshots` |
| MasterData | `Departments`, `Warehouses`, `WarehouseBins`, `Suppliers`, `MaterialCategories`, `UnitsOfMeasure`, `ShortageReasons`, `SystemConfig`, `Materials`, `MaterialUomConversions`, `AuditLogs`, `MasterImportBatches`, `Stg_MasterMaterials`, `Stg_MasterCategories`, `Stg_MasterUnitsOfMeasure`, `Stg_MasterSuppliers`, `Stg_MasterWarehouses`, `Stg_MasterDepartments` | `UserReplicas`, `RolePermissionReplicas` | `OutboxMessages`, `InboxMessages`, `PublishedSnapshots` |
| Requisition | `CostCenters`, `WbsCodes`, `BudgetPeriods`, `DepartmentBudgets`, `IssueRequests`, `IssueRequestDetails`, `IssueApprovals`, `IssueApprovalRules`, `BudgetTransactions`, `BudgetTopUpRequests`, `DocumentCounters`, `AuditLogs` | `UserReplicas`, `DepartmentReplicas`, `MaterialReplicas`, `UnitReplicas`, `WarehouseReplicas`, `RolePermissionReplicas` | `OutboxMessages`, `InboxMessages`, `PublishedSnapshots` |
| Warehouse | `PickOrders`, `PickOrderLines`, `CancelledRequests`, `FiscalPeriods`, `InventoryBalances`, `InventoryLots`, `InventoryLedger`, `Packages`, `PickingSessions`, `PickingScans`, `PickingExceptionLogs`, `IssueTransactions`, `IssueTransactionLines`, `DocumentCounters`, `AuditLogs`, `ReceivingOrders`, `ReceivingOrderLines`, `InboundOrders`, `InboundOrderLines`, `GoodsReceipts`, `GoodsReceiptDetails`, `ReceivingScans`, `ReceivingDiscrepancies`, `CancelledReceivings`, `FiscalPeriodHistories`, `SAPImportBatches`, `SAPImportDetails`, `ReconciliationResults`, `AccountingAdjustments`, `IqcInspections`, `PutAwayTasks`, `VendorReturns`, `VendorReturnDetails`, `StocktakeSessions`, `StocktakeLines` | `UserReplicas`, `DepartmentReplicas`, `MaterialReplicas`, `UnitReplicas`, `WarehouseReplicas`, `BinReplicas`, `ShortageReasonReplicas`, `RolePermissionReplicas`, `SupplierReplicas`, `CategoryReplicas` | `OutboxMessages`, `InboxMessages`, `PublishedSnapshots` |
| Procurement | `PurchaseOrders`, `PurchaseOrderDetails`, `InboundRequests`, `InboundRequestDetails`, `InboundApprovals`, `MonthlyPurchasePlans`, `MonthlyPurchasePlanItems`, `PurchaseOrderPlanLinks`, `PurchaseRequests`, `PurchaseRequestDetails`, `DocumentCounters`, `AuditLogs`, `InboundRequestPlanLinks` | `UserReplicas`, `DepartmentReplicas`, `MaterialReplicas`, `UnitReplicas`, `WarehouseReplicas`, `BinReplicas`, `ShortageReasonReplicas`, `SupplierReplicas`, `CategoryReplicas`, `RolePermissionReplicas` | `OutboxMessages`, `InboxMessages`, `PublishedSnapshots` |
| Notification | `EmailNotifications`, `EmailDocuments` | `UserReplicas`, `DepartmentReplicas`, `MaterialReplicas`, `UnitReplicas`, `WarehouseReplicas`, `BinReplicas`, `SupplierReplicas`, `RolePermissionReplicas` | `OutboxMessages`, `InboxMessages`, `PublishedSnapshots` |
| Reporting | `AuditLogs` | `UserReplicas`, `RolePermissionReplicas` | `OutboxMessages`, `InboxMessages`, `PublishedSnapshots` |

<!-- AUTO:END table-list -->

## 5. Event

<!-- AUTO:BEGIN events -->

| Event | Từ | Tới | Nội dung |
|---|---|---|---|
| `warehouse.budget-top-up.approved`<br>`BudgetTopUpApproved` | Warehouse | Requisition | `adjustmentId`, `adjustmentNumber`, `departmentId`, `budgetPeriodId`, `amount`, `reason`, `actor` |
| `requisition.budget-top-up.posted`<br>`BudgetTopUpPosted` | Requisition | Warehouse | `adjustmentId`, `budgetTransactionId`, `error` |
| `audit.recorded`<br>`AuditRecorded` | mọi service | Reporting | `service`, `sourceId`, `userId`, `userName`, `action`, `entityType`, `entityId`, `oldValue`, `newValue`, `deviceId`, `ipAddress`, `description`, `correlationId`, `createdAt` |
| `identity.user.changed`<br>`UserChanged` | Identity | MasterData, Requisition, Warehouse, Procurement, Notification, Reporting | `id`, `userName`, `fullName`, `departmentId`, `isActive`, `email`, `phoneNumber`, `jobTitle`, `roles` |
| `identity.role-permissions.changed`<br>`RolePermissionsChanged` | Identity | MasterData, Requisition, Warehouse, Procurement, Notification, Reporting | `roleId`, `roleCode`, `isActive`, `permissions` |
| `masterdata.department.changed`<br>`DepartmentChanged` | MasterData | Identity, Requisition, Warehouse, Procurement, Notification | `id`, `code`, `name`, `isActive`, `managerUserId` |
| `requisition.issue-request.approved`<br>`IssueRequestApproved` | Requisition | Warehouse | `id`, `requestNumber`, `requesterUserId`, `departmentId`, `warehouseId`, `assignedLeaderUserId`, `backupLeaderUserId`, `assignedGpsUserId`, `requestDate`, `requiredDate`, `purpose`, `notes`, `totalAmount`, `budgetAmount`, `approvedAt`, `lines` |
| `requisition.issue-request.cancel-requested`<br>`IssueCancelRequested` | Requisition | Warehouse | `requestId`, `requestNumber`, `reason`, `actor` |
| `warehouse.issue-cancel.decided`<br>`IssueCancelDecided` | Warehouse | Requisition | `requestId`, `accepted`, `reason`, `rejectedBecause`, `actor` |
| `warehouse.picking.progress-changed`<br>`PickingProgressChanged` | Warehouse | Requisition | `requestId`, `fulfillmentStatus` |
| `warehouse.goods.issued`<br>`GoodsIssued` | Warehouse | Requisition | `requestId`, `transactionNumber`, `issuedAt`, `isShortClosed`, `closingReason`, `lines`, `actor` |
| `masterdata.material.changed`<br>`MaterialChanged` | MasterData | Requisition, Warehouse, Procurement, Notification | `id`, `materialCode`, `materialName`, `description`, `categoryId`, `uomId`, `supplierId`, `defaultWarehouseId`, `destinationWarehouseId`, `defaultBinId`, `expiryDate`, `materialRoutingType`, `budgetRequired`, `packingRequired`, `masterMaterialSize`, `allowSizeRounding`, `fifoRequired`, `standardPrice`, `minStockLevel`, `isActive`, `pickingStrategy` |
| `masterdata.unit.changed`<br>`UnitOfMeasureChanged` | MasterData | Requisition, Warehouse, Procurement, Notification | `id`, `code`, `name`, `isActive` |
| `masterdata.warehouse.changed`<br>`WarehouseChanged` | MasterData | Requisition, Warehouse, Procurement, Notification | `id`, `code`, `name`, `warehouseType`, `isActive` |
| `masterdata.bin.changed`<br>`WarehouseBinChanged` | MasterData | Warehouse, Procurement, Notification | `id`, `warehouseId`, `code`, `name`, `zoneCode`, `rackCode`, `shelfLevel`, `binPurpose`, `isActive` |
| `masterdata.shortage-reason.changed`<br>`ShortageReasonChanged` | MasterData | Warehouse, Procurement | `id`, `code`, `nameEn`, `nameVi`, `scope`, `sortOrder`, `isActive` |
| `masterdata.supplier.changed`<br>`SupplierChanged` | MasterData | Warehouse, Procurement, Notification | `id`, `code`, `name`, `contactName`, `email`, `phone`, `address`, `isActive` |
| `masterdata.category.changed`<br>`MaterialCategoryChanged` | MasterData | Warehouse, Procurement | `id`, `code`, `name`, `isActive` |
| `requisition.issue-request.notice`<br>`IssueRequestNotice` | Requisition | Notification | `eventType`, `id`, `requestNumber`, `requesterUserId`, `departmentId`, `warehouseId`, `purpose`, `approvalStatus`, `totalAmount`, `budgetAmount`, `comment`, `approvers`, `lines`, `actor` |
| `requisition.budget.top-up-requested`<br>`BudgetTopUpRequested` | Requisition | Notification | `id`, `yearMonth`, `scopeLabel`, `amount`, `reason`, `contactEmail`, `actor` |
| `procurement.supplier-email.requested`<br>`SupplierEmailRequested` | Procurement | Notification | `order`, `actor` |
| `warehouse.stock.low`<br>`LowStockDetected` | Warehouse | Notification | `materialId`, `warehouseId`, `availableQuantity`, `minStockLevel` |
| `procurement.purchase-order.sent`<br>`PurchaseOrderSent` | Procurement | Warehouse, Notification | `id`, `poNumber`, `supplierId`, `supplierName`, `supplierCode`, `supplierEmail`, `warehouseId`, `binId`, `orderDate`, `expectedDate`, `totalAmount`, `notes`, `createdByUserId`, `submittedAt`, `sentAt`, `createdAt`, `lines`, `packages` |
| `procurement.inbound-request.sent`<br>`InboundRequestSent` | Procurement | Warehouse, Notification | `id`, `requestNumber`, `inboundType`, `requesterUserId`, `departmentId`, `warehouseId`, `binId`, `supplierId`, `purchaseOrderId`, `referencePoNumber`, `requestDate`, `expectedDate`, `purpose`, `notes`, `totalQuantity`, `totalAmount`, `submittedAt`, `sentAt`, `sentByUserId`, `createdAt`, `lines`, `packages` |
| `procurement.receiving.cancel-requested`<br>`ReceivingCancelRequested` | Procurement | Warehouse | `documentType`, `documentId`, `number`, `reason`, `actor` |
| `warehouse.receiving-cancel.decided`<br>`ReceivingCancelDecided` | Warehouse | Procurement | `documentType`, `documentId`, `accepted`, `reason`, `rejectedBecause`, `actor` |
| `warehouse.purchase-order.received`<br>`PurchaseOrderReceived` | Warehouse | Procurement | `orderId`, `status`, `at`, `lines`, `actor` |
| `warehouse.inbound-request.received`<br>`InboundRequestReceived` | Warehouse | Procurement | `requestId`, `receivingStatus`, `at`, `lines`, `actor` |

<!-- AUTO:END events -->

`Contracts` chỉ được thêm trường tùy chọn; đổi nghĩa thì tạo event mới.

## 6. Mã lỗi

<!-- AUTO:BEGIN errors -->

| Mã | HTTP | Service |
|---|---|---|
| `ALREADY_ISSUED` | 409, 422 | Warehouse |
| `BUDGET_ALREADY_REFUNDED` | 409 | Requisition |
| `BUDGET_ALREADY_RESERVED` | 409 | Requisition |
| `BUDGET_INSUFFICIENT` | 422 | Requisition |
| `BUDGET_NOT_CONFIGURED` | 404, 422 | Requisition |
| `BUDGET_PERIOD_CLOSED` | 422 | Requisition |
| `BUDGET_PERIOD_OVERLAP` | 422 | Requisition |
| `BUSINESS_RULE` | 422 | Warehouse |
| `CLAIM_EXPIRED` | 409 | Warehouse |
| `CONCURRENCY_CONFLICT` | 409 | Identity, MasterData, Requisition, Warehouse, Procurement |
| `CONFLICT` | 409 | Requisition, Warehouse |
| `DEPARTMENT_MISMATCH` | 403, 422 | Requisition, Warehouse, Procurement |
| `DUPLICATE_CODE` | 422 | Identity, MasterData, Requisition, Warehouse, Procurement |
| `EMAIL_ALREADY_SENT` | 422 | Notification |
| `EXCEEDS_ORDERED` | 422 | Warehouse |
| `EXCEEDS_REQUESTED` | 422 | Warehouse |
| `FIFO_VIOLATION` | 422 | Warehouse |
| `FORBIDDEN` | 403 | Identity, Requisition, Warehouse, Procurement |
| `INSUFFICIENT_STOCK` | 422 | Warehouse |
| `INVALID_CREDENTIALS` | 401 | Identity |
| `INVALID_PACKING_SIZE` | 422 | MasterData |
| `INVALID_STATUS_TRANSITION` | 409, 422 | Requisition, Warehouse, Procurement |
| `LOOSE_EXCEEDS_PACK_SIZE` | 422 | Warehouse |
| `LOOSE_NOT_ALLOWED` | 422 | Warehouse |
| `MATERIAL_INACTIVE` | 422 | Requisition |
| `MATERIAL_NOT_IN_REQUEST` | 422 | Warehouse |
| `MATERIAL_ROUTING_MISMATCH` | 422 | MasterData, Requisition |
| `NOTHING_PICKED` | 422 | Warehouse |
| `NOTHING_RECEIVED` | 422 | Warehouse |
| `NOT_CLAIM_OWNER` | 403 | Warehouse |
| `NOT_FOUND` | 404 | Identity, MasterData, Requisition, Warehouse, Procurement, Notification |
| `NOT_REQUEST_OWNER` | 403 | Requisition, Warehouse, Procurement |
| `NO_ACTIVE_CLAIM` | 422 | Warehouse |
| `OPENED_PACKAGE_REQUIRED` | 422 | Warehouse |
| `PACKAGE_ALREADY_RECEIVED` | 409 | Warehouse |
| `PACKAGE_ALREADY_SCANNED` | 409 | Warehouse |
| `PACKAGE_NOT_AVAILABLE` | 409, 422 | Warehouse |
| `PACKAGE_NOT_EXPECTED` | 409, 422 | Warehouse |
| `PACKAGE_NOT_FOUND` | 404 | Warehouse |
| `PACKAGE_WRONG_MATERIAL` | 422 | Warehouse |
| `PACKAGE_WRONG_PO` | 422 | Warehouse |
| `PACKAGE_WRONG_WAREHOUSE` | 422 | Warehouse |
| `PERIOD_ALREADY_OPEN` | 409, 422 | Warehouse |
| `PERIOD_CLOSED` | 409 | Warehouse |
| `PERIOD_NOT_FOUND` | 404, 422 | Warehouse |
| `PERIOD_NOT_READY_TO_CLOSE` | 422 | Warehouse |
| `PICKING_ALREADY_CLAIMED` | 409 | Warehouse |
| `PICKING_INCOMPLETE` | 422 | Warehouse |
| `PO_DUPLICATE_MATERIAL` | 422 | Procurement |
| `PO_NOT_CANCELLABLE` | 422 | Procurement |
| `PO_NOT_EDITABLE` | 422 | Procurement |
| `PO_NOT_RECEIVABLE` | 422 | Warehouse |
| `PO_NO_LINES` | 422 | Procurement |
| `REASON_REQUIRED` | 422 | Requisition, Warehouse, Procurement |
| `REFRESH_TOKEN_EXPIRED` | 401 | Identity |
| `REFRESH_TOKEN_INVALID` | 401 | Identity |
| `REQUEST_ALREADY_DECIDED` | 409 | Requisition, Procurement |
| `REQUEST_EMPTY` | 422 | Requisition, Procurement |
| `REQUEST_NOT_EDITABLE` | 422 | Requisition, Procurement |
| `REQUEST_NOT_PICKABLE` | 422 | Warehouse |
| `SAP_BATCH_REJECTED` | 422 | Warehouse |
| `SAP_NOT_RECONCILED` | 422 | Warehouse |
| `SAP_UNSUPPORTED_FORMAT` | 422 | Warehouse |
| `SCAN_ALREADY_VOIDED` | 409, 422 | Warehouse |
| `UNAUTHORIZED` | 401 | Identity, Requisition |
| `USER_INACTIVE` | 401 | Identity |
| `VALIDATION_FAILED` | 422 | Identity, MasterData, Requisition, Warehouse, Procurement |

<!-- AUTO:END errors -->

Ngoài ra: `VALIDATION_FAILED` với HTTP 400 khi dữ liệu sai dạng, `INTERNAL_ERROR` với HTTP 500, `NOT_MIGRATED` với HTTP 501.

## 7. Quyền theo vai trò

Dữ liệu mẫu lúc cài. Admin đổi được ở **System → Roles & Permissions**.

<!-- AUTO:BEGIN permissions -->

| Quyền | Admin | Requester | Leader | GPS | WarehouseStaff | Accounting | PM | WarehouseManager | Buyer | Viewer |
|---|---|---|---|---|---|---|---|---|---|---|
| `Menu.Dashboard` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Dashboard.View` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Menu.IssueRequests` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |  | ✓ |
| `IssueRequests.View` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |  | ✓ |
| `IssueRequests.Create` | ✓ | ✓ |  |  |  |  |  |  |  |  |
| `IssueRequests.Export` | ✓ | ✓ | ✓ | ✓ |  | ✓ | ✓ | ✓ |  | ✓ |
| `Menu.Approvals` | ✓ |  | ✓ | ✓ |  |  |  |  |  |  |
| `Approvals.Leader` | ✓ |  | ✓ |  |  |  |  |  |  |  |
| `Approvals.GPS` | ✓ |  |  | ✓ |  |  |  |  |  |  |
| `Menu.ApprovalMatrix` | ✓ |  | ✓ | ✓ |  |  | ✓ |  |  |  |
| `ApprovalMatrix.View` | ✓ |  | ✓ | ✓ |  |  | ✓ |  |  |  |
| `ApprovalMatrix.Create` | ✓ |  |  |  |  |  | ✓ |  |  |  |
| `ApprovalMatrix.Update` | ✓ |  |  |  |  |  | ✓ |  |  |  |
| `ApprovalMatrix.Delete` | ✓ |  |  |  |  |  | ✓ |  |  |  |
| `Menu.Picking` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Picking.Operate` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Picking.ForceRelease` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `Menu.OutboundStock` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ |  | ✓ |
| `OutboundStock.View` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ |  | ✓ |
| `Menu.InboundRequests` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `InboundRequests.View` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `InboundRequests.Create` | ✓ | ✓ |  | ✓ | ✓ |  | ✓ | ✓ | ✓ |  |
| `InboundRequests.Operate` | ✓ | ✓ |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Menu.PoReceiving` | ✓ | ✓ |  | ✓ | ✓ |  |  | ✓ |  |  |
| `PoReceiving.Operate` | ✓ | ✓ |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Menu.GoodsReceipts` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GoodsReceipts.View` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Menu.InboundStock` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ |  | ✓ |
| `InboundStock.View` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ |  | ✓ |
| `Menu.Inventory` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Inventory.View` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Menu.PoMonth` | ✓ |  |  | ✓ |  |  | ✓ |  | ✓ |  |
| `PoMonth.View` | ✓ |  |  | ✓ |  |  | ✓ |  | ✓ |  |
| `PoMonth.Create` | ✓ |  |  | ✓ |  |  | ✓ |  | ✓ |  |
| `PoMonth.Approve` | ✓ |  |  | ✓ |  |  | ✓ |  |  |  |
| `Menu.PurchaseRequests` | ✓ |  | ✓ | ✓ | ✓ |  | ✓ | ✓ | ✓ |  |
| `PurchaseRequests.View` | ✓ |  | ✓ | ✓ | ✓ |  | ✓ | ✓ | ✓ |  |
| `PurchaseRequests.Create` | ✓ |  | ✓ | ✓ | ✓ |  | ✓ | ✓ | ✓ |  |
| `PurchaseRequests.Approve` | ✓ |  |  | ✓ |  |  | ✓ |  |  |  |
| `Menu.PurchaseOrders` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `PurchaseOrders.View` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `PurchaseOrders.Create` | ✓ |  |  | ✓ |  |  | ✓ |  | ✓ |  |
| `Menu.Materials` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Materials.View` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Materials.Create` | ✓ |  |  |  |  |  |  | ✓ |  |  |
| `Materials.Update` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Materials.Import` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Materials.Export` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Menu.Categories` | ✓ |  |  | ✓ | ✓ |  | ✓ | ✓ |  |  |
| `Categories.View` | ✓ |  |  | ✓ | ✓ |  | ✓ | ✓ |  |  |
| `Categories.Create` | ✓ |  |  |  |  |  |  | ✓ |  |  |
| `Categories.Import` | ✓ |  |  |  |  |  |  | ✓ |  |  |
| `Categories.Export` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `Menu.Uoms` | ✓ |  |  | ✓ | ✓ |  | ✓ | ✓ |  |  |
| `Uoms.View` | ✓ |  |  | ✓ | ✓ |  | ✓ | ✓ |  |  |
| `Uoms.Create` | ✓ |  |  |  |  |  |  | ✓ |  |  |
| `Uoms.Import` | ✓ |  |  |  |  |  |  | ✓ |  |  |
| `Uoms.Export` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `Menu.Suppliers` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |  |
| `Suppliers.View` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |  |
| `Suppliers.Create` | ✓ |  |  |  |  |  |  |  | ✓ |  |
| `Suppliers.Import` | ✓ |  |  |  |  |  |  |  | ✓ |  |
| `Suppliers.Export` | ✓ |  |  | ✓ |  |  | ✓ | ✓ | ✓ |  |
| `Menu.Warehouses` | ✓ |  |  | ✓ | ✓ |  | ✓ | ✓ |  |  |
| `Warehouses.View` | ✓ |  |  | ✓ | ✓ |  | ✓ | ✓ |  |  |
| `Warehouses.Create` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `Warehouses.Import` | ✓ |  |  |  |  |  |  | ✓ |  |  |
| `Warehouses.Export` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `Menu.Departments` | ✓ |  |  |  |  | ✓ | ✓ |  |  |  |
| `Departments.View` | ✓ |  |  |  |  | ✓ | ✓ |  |  |  |
| `Departments.Create` | ✓ |  |  |  |  |  |  |  |  |  |
| `Departments.Import` | ✓ |  |  |  |  |  |  |  |  |  |
| `Departments.Export` | ✓ |  |  |  |  |  |  |  |  |  |
| `Menu.Budgets` | ✓ | ✓ | ✓ | ✓ |  | ✓ | ✓ |  |  | ✓ |
| `Budgets.View` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |  |  | ✓ |
| `Budgets.Adjust` | ✓ |  |  |  |  | ✓ |  |  |  |  |
| `Menu.Sap` | ✓ |  |  |  |  | ✓ | ✓ |  |  |  |
| `Sap.View` | ✓ |  |  |  |  | ✓ | ✓ |  |  |  |
| `Sap.Write` | ✓ |  |  |  |  | ✓ |  |  |  |  |
| `Sap.Adjust` | ✓ |  |  |  |  | ✓ |  |  |  |  |
| `Sap.Close` | ✓ |  |  |  |  | ✓ |  |  |  |  |
| `Menu.Emails` | ✓ |  |  |  |  |  | ✓ |  |  |  |
| `Emails.View` | ✓ |  |  |  |  |  | ✓ |  |  |  |
| `Emails.Manage` | ✓ |  |  |  |  |  |  |  |  |  |
| `Menu.AuditLogs` | ✓ |  |  |  |  |  | ✓ |  |  |  |
| `AuditLogs.View` | ✓ |  |  |  |  |  | ✓ |  |  |  |
| `Menu.Users` | ✓ |  |  |  |  |  |  |  |  |  |
| `Users.View` | ✓ |  |  |  |  |  |  |  |  |  |
| `Users.Create` | ✓ |  |  |  |  |  |  |  |  |  |
| `Users.Update` | ✓ |  |  |  |  |  |  |  |  |  |
| `Users.Import` | ✓ |  |  |  |  |  |  |  |  |  |
| `Users.Export` | ✓ |  |  |  |  |  |  |  |  |  |
| `Menu.Roles` | ✓ |  |  |  |  |  |  |  |  |  |
| `Roles.View` | ✓ |  |  |  |  |  |  |  |  |  |
| `Roles.Create` | ✓ |  |  |  |  |  |  |  |  |  |
| `Roles.Update` | ✓ |  |  |  |  |  |  |  |  |  |
| `Roles.Import` | ✓ |  |  |  |  |  |  |  |  |  |
| `Roles.Export` | ✓ |  |  |  |  |  |  |  |  |  |
| `Menu.ShortageReasons` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `ShortageReasons.View` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |  | ✓ |
| `ShortageReasons.Create` | ✓ |  |  |  |  |  |  | ✓ |  |  |
| `ShortageReasons.Update` | ✓ |  |  |  |  |  |  | ✓ |  |  |
| `Menu.Iqc` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Iqc.Inspect` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Menu.PutAway` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `PutAway.Operate` | ✓ |  |  | ✓ | ✓ |  |  | ✓ |  |  |
| `Menu.VendorReturns` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `VendorReturns.Create` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `VendorReturns.Approve` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `VendorReturns.Dispatch` | ✓ |  |  | ✓ |  |  |  | ✓ |  |  |
| `Menu.Stocktake` | ✓ |  |  | ✓ |  | ✓ |  | ✓ |  |  |
| `Stocktake.View` | ✓ |  |  | ✓ |  | ✓ |  | ✓ |  |  |
| `Stocktake.Count` | ✓ |  |  | ✓ |  | ✓ |  | ✓ |  |  |
| `Stocktake.Approve` | ✓ |  |  | ✓ |  | ✓ |  | ✓ |  |  |
| `Iqc.View` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ |  |  |
| `PutAway.View` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ |  |  |
| `VendorReturns.View` | ✓ |  |  | ✓ | ✓ | ✓ | ✓ | ✓ |  |  |

<!-- AUTO:END permissions -->

## 8. Màn hình

<!-- AUTO:BEGIN routes -->

| Đường dẫn | Màn hình | Quyền (có một là vào được) |
|---|---|---|
| `/login` | Sign In | — |
| `/barcode-picking` | Barcode Picking | `Menu.Picking`, `Picking.Operate` |
| `/barcode-picking/:id` | Barcode Picking | `Picking.Operate` |
| `/barcode-receiving` | Barcode Receiving | `Menu.PoReceiving`, `PoReceiving.Operate` |
| `/barcode-receiving/:id` | Barcode Receiving | `PoReceiving.Operate` |
| `/picking/tablet` | Picking (Tablet) | `Menu.Picking`, `Picking.Operate` |
| `/picking/tablet/:id` | Picking (Tablet) | `Picking.Operate` |
| `/receiving/tablet` | Receiving (Tablet) | `Menu.PoReceiving`, `PoReceiving.Operate` |
| `/receiving/tablet/:id` | Receiving (Tablet) | `PoReceiving.Operate` |
| `/dashboard` | Dashboard | — |
| `/materials` | Materials | `Menu.Materials`, `Materials.View` |
| `/categories` | Categories | `Menu.Categories`, `Categories.View` |
| `/uoms` | Units of Measure | `Menu.Uoms`, `Uoms.View` |
| `/suppliers` | Suppliers | `Menu.Suppliers`, `Suppliers.View` |
| `/shortage-reasons` | Lookup | `Menu.ShortageReasons`, `ShortageReasons.View` |
| `/warehouses` | Warehouses | `Menu.Warehouses`, `Warehouses.View` |
| `/departments` | Departments | `Menu.Departments`, `Departments.View` |
| `/system/users` | User Management | `Menu.Users`, `Users.View` |
| `/system/roles` | Roles & Permissions | `Menu.Roles`, `Roles.View` |
| `/issue-requests` | Issue Requests | `Menu.IssueRequests`, `IssueRequests.View` |
| `/issue-requests/new` | New Issue Request | `IssueRequests.Create` |
| `/issue-requests/approval-rules` | Issue Approval Matrix | `Menu.ApprovalMatrix`, `ApprovalMatrix.View` |
| `/issue-requests/:id` | Issue Request Details | — |
| `/picking/desktop` | Picking (PC) | `Menu.Picking`, `Picking.Operate` |
| `/picking/desktop/:id` | Picking (PC) | `Picking.Operate` |
| `/inbound/monthly-plan` | Monthly Plan | `Menu.PoMonth`, `PoMonth.View` |
| `/purchase-requests` | Purchase Requests (PR) | `Menu.PurchaseRequests`, `PurchaseRequests.View` |
| `/purchase-orders/new` | New Purchase Order | `PurchaseOrders.Create` |
| `/purchase-orders/:id/edit` | Edit Purchase Order | `PurchaseOrders.Create` |
| `/purchase-orders` | Purchase Orders | `Menu.PurchaseOrders`, `PurchaseOrders.View` |
| `/purchase-orders/:id` | Purchase Order Details | `Menu.PurchaseOrders`, `PurchaseOrders.View` |
| `/inbound/iqc` | IQC Queue | `Menu.Iqc`, `Iqc.Inspect` |
| `/inbound/putaway` | Put-away Tasks | `Menu.PutAway`, `PutAway.Operate` |
| `/inbound/vendor-returns` | Vendor Returns (RTV) | `Menu.VendorReturns`, `VendorReturns.Create` |
| `/inbound-requests` | Inbound Requests | `Menu.InboundRequests`, `InboundRequests.View` |
| `/inventory` | Inventory | `Menu.Inventory`, `Inventory.View` |
| `/inventory/alerts` | Expiry & Aging Alerts | `Menu.Inventory`, `Inventory.View` |
| `/warehouse/stocktakes` | Cycle Count / Stocktake | `Menu.Stocktake`, `Stocktake.View` |
| `/stock/inbound` | Inbound Stock | `Menu.InboundStock`, `InboundStock.View` |
| `/stock/outbound` | Outbound Stock | `Menu.OutboundStock`, `OutboundStock.View` |
| `/budget-check` | Budget & WBS Check | — |
| `/budgets` | Budgets | `Menu.Budgets`, `Budgets.View` |
| `/emails` | Email Queue | `Menu.Emails`, `Emails.View` |
| `/sap` | SAP Reconciliation | `Menu.Sap`, `Sap.View` |
| `/audit-logs` | Audit Logs | `Menu.AuditLogs`, `AuditLogs.View` |

<!-- AUTO:END routes -->

## 9. Job nền

| Job | Service | Việc | Nhiều bản chạy cùng lúc |
|---|---|---|---|
| `OutboxPublisherWorker` | Mọi service | Đẩy event lên broker, 0,5 giây một lần | Được, mỗi bản lấy dòng khác nhau (`READPAST`) |
| `ConsumerWorker` | Mọi service | Nhận event | Được, broker chia message |
| `EmailQueueWorker` | Notification | Gửi thư | Khóa `email-pump` |
| `PickingClaimReaper` | Warehouse | Thu hồi phiên lấy hàng quá hạn | Khóa `picking-reaper` |
