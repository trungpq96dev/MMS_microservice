# 06 — Mua hàng

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Procurement/MMS.Procurement.Api`, cổng dev 5105 |
| Màn hình | `frontend/mms-web/src/app/features/purchasing/*`, `inbound/monthly-plan` |
| Test | `PurchasingFlowTests`, `BusinessRuleTests` PUR-01 tới PUR-10 |

## 1. Phạm vi

Yêu cầu mua (PR), kế hoạch tháng và đơn mua (PO), tới lúc gửi cho nhà cung cấp. Từ đó kho làm chủ số đã nhận.

## 2. Trạng thái

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Submitted
    Submitted --> Sent: gửi nhà cung cấp
    Sent --> PartiallyReceived: kho báo
    Sent --> Completed: kho báo
    PartiallyReceived --> Completed
    Draft --> Cancelled
    Submitted --> Cancelled
    Sent --> CancelRequested: xin hủy
    CancelRequested --> Cancelled: kho đồng ý
    CancelRequested --> Sent: kho từ chối
```

| Chứng từ | Trạng thái |
|---|---|
| PR | `Draft` → `Submitted` → `Approved` → đã ra PO; hoặc `Rejected`, `Cancelled` |
| Kế hoạch tháng | `Draft` → `Submitted` → `Approved` → `Closed` |

## 3. Quy tắc nghiệp vụ

**PR**

- Phải có mục đích và ít nhất một dòng số lượng lớn hơn 0. Từ chối phải có lý do.
- Chỉ PR đã duyệt mới ra PO, và chỉ một lần, kể cả khi nhiều người bấm cùng lúc.

**Kế hoạch tháng**

- Mỗi kho mỗi tháng một kế hoạch, mỗi vật tư một dòng.
- Số gợi ý = (tồn tối thiểu + tiêu hao trung bình 3 tháng) − (tồn hiện có + hàng đang về).
- Nhà cung cấp của dòng phải trùng nhà cung cấp của vật tư trong danh mục; sai thì chặn ngay lúc lưu.
- Kế hoạch đã duyệt sinh được PO hoặc phiếu nhập, gom theo nhà cung cấp. Cả hai trừ chung một trần: tổng đã đặt không bao giờ vượt số kế hoạch.
- Hủy hoặc sửa bớt chứng từ thì phần chưa nhận được trả về kế hoạch.

**PO**

- Mỗi vật tư một dòng, số lượng lớn hơn 0, đơn giá không âm.
- Sửa dùng header `If-Match` mang `rowVersion`. Đã gửi thì không sửa được, vì tem kiện đã in.
- Gửi đơn chốt luôn mã kiện: đặt 45, quy cách 20 thì ra ba kiện 20, 20, 5.
- Hủy phải có lý do. Đơn đã gửi phải hỏi kho; đã nhận hàng thì không hủy được, chỉ đóng thiếu.

## 4. API

<!-- AUTO:BEGIN api Procurement PurchaseRequests MonthlyPurchasePlans PurchaseOrders -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/purchase-requests` | Tìm yêu cầu mua | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/purchase-requests/{id}` | Chi tiết yêu cầu mua | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/purchase-requests` | Tạo yêu cầu mua | `PurchaseRequest.Create` | `PurchaseRequests.Create`, `PoMonth.Create` | Admin, Leader, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `PUT /api/purchase-requests/{id}` | Sửa yêu cầu mua nháp | `PurchaseRequest.Create` | `PurchaseRequests.Create`, `PoMonth.Create` | Admin, Leader, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `POST /api/purchase-requests/{id}/submit` | Trình yêu cầu mua | `PurchaseRequest.Create` | `PurchaseRequests.Create`, `PoMonth.Create` | Admin, Leader, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `POST /api/purchase-requests/{id}/approve` | Duyệt yêu cầu mua | `PurchaseRequest.Approve` | `PurchaseRequests.Approve`, `PoMonth.Approve` | Admin, GPS, PM |
| `POST /api/purchase-requests/{id}/reject` | Từ chối yêu cầu mua | `PurchaseRequest.Approve` | `PurchaseRequests.Approve`, `PoMonth.Approve` | Admin, GPS, PM |
| `POST /api/purchase-requests/{id}/cancel` | Hủy yêu cầu mua | `PurchaseRequest.Create` | `PurchaseRequests.Create`, `PoMonth.Create` | Admin, Leader, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `POST /api/purchase-requests/{id}/convert-to-po` | Chuyển PR đã duyệt thành một hoặc nhiều Đơn mua hàng (PO) gom theo NCC. | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `GET /api/po-month` | Danh sách kế hoạch tháng | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/po-month/{id}` | Chi tiết kế hoạch kèm đơn đã sinh | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/po-month` | Tạo kế hoạch tháng | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `PUT /api/po-month/{id}` | Sửa kế hoạch nháp | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `POST /api/po-month/{id}/submit` | Trình kế hoạch | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `POST /api/po-month/{id}/approve` | Duyệt kế hoạch | `PurchaseRequest.Approve` | `PurchaseRequests.Approve`, `PoMonth.Approve` | Admin, GPS, PM |
| `POST /api/po-month/{id}/close` | Đóng kế hoạch | `PurchaseRequest.Approve` | `PurchaseRequests.Approve`, `PoMonth.Approve` | Admin, GPS, PM |
| `POST /api/po-month/{id}/create-purchase-orders` | 1-click gom các dòng kế hoạch đã duyệt theo Nhà cung cấp để sinh PO hàng loạt. | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `POST /api/po-month/{id}/generate-inbound-requests` | Gom các dòng kế hoạch đã duyệt theo Nhà cung cấp để tạo Inbound Orders (Draft). | `InboundRequest.Create` | `InboundRequests.Create` | Admin, Requester, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `GET /api/purchase-orders` | Danh sách đơn mua, lọc theo trạng thái, kho và người tạo. | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/purchase-orders/{id}` | Chi tiết đơn mua | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/purchase-orders/by-number/{poNumber}` | Tra đơn theo mã, dùng khi quét PO QR trên tablet. | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/purchase-orders` | Tạo đơn mua nháp | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `PUT /api/purchase-orders/{id}` | Sửa đơn mua nháp; cần header If-Match | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `POST /api/purchase-orders/{id}/submit` | Trình đơn mua | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `POST /api/purchase-orders/{id}/send` | Gửi đơn cho nhà cung cấp và sinh QR kiện. | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `POST /api/purchase-orders/{id}/resend-email` | Gửi lại thư đặt hàng kèm tem QR cho nhà cung cấp. | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |
| `POST /api/purchase-orders/{id}/cancel` | Hủy đơn mua; đã gửi thì phải chờ kho trả lời | `PurchaseOrder.Write` | `PurchaseOrders.Create` | Admin, GPS, PM, Buyer |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/purchase-requests/{id}

Chi tiết yêu cầu mua

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase request not found. |

#### POST /api/purchase-requests

Tạo yêu cầu mua

`SavePurchaseRequestInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `warehouseId` | `int` | Có | — |
| `requiredDate` | `DateOnly?` | Không | — |
| `purpose` | `string` | Có | — |
| `notes` | `string?` | Không | — |
| `lines` | `IReadOnlyList<PurchaseRequestLineInput>` | Có | — |

`PurchaseRequestLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `suggestedSupplierId` | `int?` | Không | — |
| `requestedQuantity` | `decimal` | Có | — |
| `estimatedUnitPrice` | `decimal?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Warehouse not found. |
| 422 | `REQUEST_EMPTY` | Purchase request must contain at least one material. |
| 422 | `VALIDATION_FAILED` | Please enter a purchase purpose. |

#### PUT /api/purchase-requests/{id}

Sửa yêu cầu mua nháp

`SavePurchaseRequestInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `warehouseId` | `int` | Có | — |
| `requiredDate` | `DateOnly?` | Không | — |
| `purpose` | `string` | Có | — |
| `notes` | `string?` | Không | — |
| `lines` | `IReadOnlyList<PurchaseRequestLineInput>` | Có | — |

`PurchaseRequestLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `suggestedSupplierId` | `int?` | Không | — |
| `requestedQuantity` | `decimal` | Có | — |
| `estimatedUnitPrice` | `decimal?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase request not found. |
| 409 | `INVALID_STATUS_TRANSITION` | This purchase request is no longer in Draft status. |
| 422 | `REQUEST_EMPTY` | Purchase request must contain at least one material. |
| 422 | `REQUEST_NOT_EDITABLE` | Only draft purchase requests can be edited. |
| 422 | `VALIDATION_FAILED` | Please enter a purchase purpose. |

#### POST /api/purchase-requests/{id}/submit

Trình yêu cầu mua

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase request not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Purchase request status was concurrently modified. |
| 422 | `INVALID_STATUS_TRANSITION` | Purchase request is currently in '{StatusLabel}' status and cannot transition to '{to}'. |

#### POST /api/purchase-requests/{id}/approve

Duyệt yêu cầu mua

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase request not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Purchase request status was concurrently modified. |
| 422 | `INVALID_STATUS_TRANSITION` | Purchase request is currently in '{StatusLabel}' status and cannot transition to '{to}'. |

#### POST /api/purchase-requests/{id}/reject

Từ chối yêu cầu mua

`RejectPurchaseRequestInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase request not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Purchase request status was concurrently modified. |
| 422 | `INVALID_STATUS_TRANSITION` | Purchase request is currently in '{StatusLabel}' status and cannot transition to '{to}'. |
| 422 | `REASON_REQUIRED` | Rejection reason is required. |

#### POST /api/purchase-requests/{id}/cancel

Hủy yêu cầu mua

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase request not found. |
| 409 | `INVALID_STATUS_TRANSITION` | This purchase request was just changed by another user. Please reload and try again. |
| 422 | `INVALID_STATUS_TRANSITION` | Only Draft or Submitted requests can be cancelled. |

#### POST /api/purchase-requests/{id}/convert-to-po

Chuyển PR đã duyệt thành một hoặc nhiều Đơn mua hàng (PO) gom theo NCC.

`ConvertPrToPoInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `defaultSupplierId` | `int?` | Không | — |
| `expectedDate` | `DateOnly?` | Không | — |
| `autoSubmit` | `bool` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase request not found.<br>Supplier not found.<br>Purchase order not found.<br>Warehouse #{warehouseId} was not found.<br>Material #{MaterialId} was not found. |
| 409 | `INVALID_STATUS_TRANSITION` | This purchase request was already processed by another user.<br>This purchase order was just processed by another user. |
| 422 | `INVALID_STATUS_TRANSITION` | Only approved purchase requests can be converted into Purchase Orders (POs).<br>Order is in '{Status}' status and cannot transition to '{to}'. |
| 422 | `PO_DUPLICATE_MATERIAL` | Each material can appear only once in a purchase order; please combine quantities on a single line. |
| 422 | `PO_NO_LINES` | Purchase order has no line items.<br>Purchase order must have at least one line item. |
| 422 | `REQUEST_EMPTY` | Purchase request has no material lines. |
| 422 | `VALIDATION_FAILED` | Warehouse {Code} is inactive.<br>Selected bin does not belong to the chosen warehouse.<br>Ordered quantity must be greater than 0.<br>Unit price cannot be negative.<br>Material {MaterialCode} is inactive. |

Ghi audit: `Submit`, `Create`.

#### GET /api/po-month/{id}

Chi tiết kế hoạch kèm đơn đã sinh

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Monthly purchase plan not found. |

#### POST /api/po-month

Tạo kế hoạch tháng

`CreateMonthlyPlanInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `planYear` | `int` | Có | — |
| `planMonth` | `int` | Có | — |
| `warehouseId` | `int` | Có | — |
| `notes` | `string?` | Không | — |
| `items` | `IReadOnlyList<MonthlyPlanItemInput>` | Có | — |

`MonthlyPlanItemInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `supplierId` | `int?` | Không | — |
| `currentStockSnapshot` | `decimal` | Có | — |
| `minStockLevel` | `decimal` | Có | — |
| `avgMonthlyUsage` | `decimal` | Có | — |
| `suggestedQuantity` | `decimal` | Có | — |
| `plannedQuantity` | `decimal` | Có | — |
| `unitPrice` | `decimal` | Có | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Warehouse not found. |
| 422 | `DUPLICATE_CODE` | A monthly purchase plan for {PlanMonth}/{PlanYear} already exists for this warehouse ({PlanCode}). |
| 422 | `REQUEST_EMPTY` | Monthly purchase plan must include at least one material line. |
| 422 | `VALIDATION_FAILED` | Plan month must be between 1 and 12. |

#### PUT /api/po-month/{id}

Sửa kế hoạch nháp

`UpdateMonthlyPlanInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `notes` | `string?` | Không | — |
| `items` | `IReadOnlyList<MonthlyPlanItemInput>` | Có | — |

`MonthlyPlanItemInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `supplierId` | `int?` | Không | — |
| `currentStockSnapshot` | `decimal` | Có | — |
| `minStockLevel` | `decimal` | Có | — |
| `avgMonthlyUsage` | `decimal` | Có | — |
| `suggestedQuantity` | `decimal` | Có | — |
| `plannedQuantity` | `decimal` | Có | — |
| `unitPrice` | `decimal` | Có | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Monthly purchase plan not found. |
| 409 | `INVALID_STATUS_TRANSITION` | This plan is no longer in Draft status. |
| 422 | `REQUEST_EMPTY` | Monthly purchase plan must include at least one material line. |
| 422 | `REQUEST_NOT_EDITABLE` | Only draft monthly plans can be edited. |

#### POST /api/po-month/{id}/submit

Trình kế hoạch

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Monthly purchase plan not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Plan status was concurrently modified. |
| 422 | `INVALID_STATUS_TRANSITION` | Plan is currently in '{StatusLabel}' status and cannot transition to '{to}'. |

#### POST /api/po-month/{id}/approve

Duyệt kế hoạch

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Monthly purchase plan not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Plan status was concurrently modified. |
| 422 | `INVALID_STATUS_TRANSITION` | Plan is currently in '{StatusLabel}' status and cannot transition to '{to}'. |

#### POST /api/po-month/{id}/close

Đóng kế hoạch

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Monthly purchase plan not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Plan status was concurrently modified. |
| 422 | `INVALID_STATUS_TRANSITION` | Plan is currently in '{StatusLabel}' status and cannot transition to '{to}'. |

#### POST /api/po-month/{id}/create-purchase-orders

1-click gom các dòng kế hoạch đã duyệt theo Nhà cung cấp để sinh PO hàng loạt.

`CreatePosFromMonthlyPlanInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `planItemIds` | `IReadOnlyList<int>?` | Không | — |
| `expectedDate` | `DateOnly?` | Không | — |
| `autoSubmit` | `bool` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Monthly purchase plan not found.<br>Supplier not found.<br>Purchase order not found.<br>Warehouse #{warehouseId} was not found.<br>Material #{MaterialId} was not found. |
| 409 | `CONCURRENCY_CONFLICT` | {MaterialCode}: this plan line was just ordered by someone else. Please reload the plan and try again. |
| 409 | `INVALID_STATUS_TRANSITION` | This purchase order was just processed by another user. |
| 422 | `INVALID_STATUS_TRANSITION` | Only approved monthly plans can generate Purchase Orders (POs).<br>Order is in '{Status}' status and cannot transition to '{to}'. |
| 422 | `PO_DUPLICATE_MATERIAL` | Each material can appear only once in a purchase order; please combine quantities on a single line. |
| 422 | `PO_NO_LINES` | Purchase order has no line items.<br>Purchase order must have at least one line item. |
| 422 | `VALIDATION_FAILED` | No plan items have remaining quantity to order.<br>Warehouse {Code} is inactive.<br>Selected bin does not belong to the chosen warehouse.<br>Ordered quantity must be greater than 0.<br>Unit price cannot be negative.<br>Material {MaterialCode} is inactive. |

Ghi audit: `Submit`, `Create`.

#### POST /api/po-month/{id}/generate-inbound-requests

Gom các dòng kế hoạch đã duyệt theo Nhà cung cấp để tạo Inbound Orders (Draft).

`CreatePosFromMonthlyPlanInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `planItemIds` | `IReadOnlyList<int>?` | Không | — |
| `expectedDate` | `DateOnly?` | Không | — |
| `autoSubmit` | `bool` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_REQUEST_OWNER` | Only the requester can submit this request. |
| 404 | `NOT_FOUND` | Monthly purchase plan not found.<br>Inbound request not found.<br>User account not found.<br>Warehouse not found. |
| 409 | `CONCURRENCY_CONFLICT` | {MaterialCode}: this plan line was just ordered by someone else. Please reload the plan and try again. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request is no longer in '{expected}' status. |
| 422 | `INVALID_STATUS_TRANSITION` | Only approved monthly plans can generate Inbound Orders. |
| 422 | `REQUEST_EMPTY` | Inbound request must contain at least one material. |
| 422 | `VALIDATION_FAILED` | No plan items have remaining quantity to order.<br>Selected supplier was not found.<br>No department is configured.<br>No active warehouse is configured in the system.<br>Selected bin does not belong to the chosen warehouse.<br>Invalid inbound request type.<br>Expected delivery date cannot be earlier than today. |

Ghi audit: `Create`.

#### GET /api/purchase-orders/{id}

Chi tiết đơn mua

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |

#### GET /api/purchase-orders/by-number/{poNumber}

Tra đơn theo mã, dùng khi quét PO QR trên tablet.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order {poNumber} not found. |

#### POST /api/purchase-orders

Tạo đơn mua nháp

`SavePurchaseOrderRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `supplierName` | `string` | Có | — |
| `supplierCode` | `string?` | Không | — |
| `warehouseId` | `int` | Có | — |
| `binId` | `int?` | Không | — |
| `orderDate` | `DateOnly` | Có | — |
| `expectedDate` | `DateOnly?` | Không | — |
| `notes` | `string?` | Không | — |
| `lines` | `IReadOnlyList<PurchaseOrderLineInput>` | Có | — |
| `supplierId` | `int?` | Không | — |
| `supplierEmail` | `string?` | Không | — |

`PurchaseOrderLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `orderedQuantity` | `decimal` | Có | — |
| `unitPrice` | `decimal` | Có | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Warehouse #{warehouseId} was not found.<br>Material #{MaterialId} was not found. |
| 422 | `PO_DUPLICATE_MATERIAL` | Each material can appear only once in a purchase order; please combine quantities on a single line. |
| 422 | `PO_NO_LINES` | Purchase order must have at least one line item. |
| 422 | `VALIDATION_FAILED` | Warehouse {Code} is inactive.<br>Selected bin does not belong to the chosen warehouse.<br>Ordered quantity must be greater than 0.<br>Unit price cannot be negative.<br>Material {MaterialCode} is inactive. |

Ghi audit: `Create`.

#### PUT /api/purchase-orders/{id}

Sửa đơn mua nháp; cần header If-Match

`SavePurchaseOrderRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `supplierName` | `string` | Có | — |
| `supplierCode` | `string?` | Không | — |
| `warehouseId` | `int` | Có | — |
| `binId` | `int?` | Không | — |
| `orderDate` | `DateOnly` | Có | — |
| `expectedDate` | `DateOnly?` | Không | — |
| `notes` | `string?` | Không | — |
| `lines` | `IReadOnlyList<PurchaseOrderLineInput>` | Có | — |
| `supplierId` | `int?` | Không | — |
| `supplierEmail` | `string?` | Không | — |

`PurchaseOrderLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `orderedQuantity` | `decimal` | Có | — |
| `unitPrice` | `decimal` | Có | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found.<br>Warehouse #{warehouseId} was not found.<br>Material #{MaterialId} was not found. |
| 409 | `CONCURRENCY_CONFLICT` | This purchase order was updated by another user. Please refresh and try again.<br>The monthly plan line backing this order changed while it was being edited. Please reload the order and try again. |
| 422 | `PO_DUPLICATE_MATERIAL` | Each material can appear only once in a purchase order; please combine quantities on a single line. |
| 422 | `PO_NOT_EDITABLE` | Order is in '{Status}' status. Once sent to the supplier, package QR labels have been printed and line items cannot be modified. |
| 422 | `PO_NO_LINES` | Purchase order must have at least one line item. |
| 422 | `VALIDATION_FAILED` | Warehouse {Code} is inactive.<br>Selected bin does not belong to the chosen warehouse.<br>Ordered quantity must be greater than 0.<br>Unit price cannot be negative.<br>Material {MaterialCode} is inactive. |

Ghi audit: `Update`.

#### POST /api/purchase-orders/{id}/submit

Trình đơn mua

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |
| 409 | `INVALID_STATUS_TRANSITION` | This purchase order was just processed by another user. |
| 422 | `INVALID_STATUS_TRANSITION` | Order is in '{Status}' status and cannot transition to '{to}'. |
| 422 | `PO_NO_LINES` | Purchase order has no line items. |

Ghi audit: `Submit`.

#### POST /api/purchase-orders/{id}/send

Gửi đơn cho nhà cung cấp và sinh QR kiện.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |
| 409 | `INVALID_STATUS_TRANSITION` | This purchase order was just processed by another user. |
| 422 | `INVALID_STATUS_TRANSITION` | Order is in '{Status}' status; only submitted orders can be sent to the supplier. |
| 422 | `PO_NO_LINES` | Purchase order has no line items. |

Ghi audit: `PoSend`.

#### POST /api/purchase-orders/{id}/resend-email

Gửi lại thư đặt hàng kèm tem QR cho nhà cung cấp.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |
| 422 | `INVALID_STATUS_TRANSITION` | Emails can only be resent for purchase orders already sent to the supplier. |

Phát event: `procurement.supplier-email.requested`.

#### POST /api/purchase-orders/{id}/cancel

Hủy đơn mua; đã gửi thì phải chờ kho trả lời

`CancelPurchaseOrderRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |
| 409 | `INVALID_STATUS_TRANSITION` | This purchase order was just processed by another user. |
| 422 | `PO_NOT_CANCELLABLE` | Order is in '{Status}' status and cannot be cancelled.<br>This order has already been partially received and cannot be cancelled. Please close it after receiving completes. |
| 422 | `VALIDATION_FAILED` | Cancellation reason is required. |

Phát event: `procurement.receiving.cancel-requested`.

Ghi audit: `Cancel`.

<!-- AUTO:END api Procurement PurchaseRequests MonthlyPurchasePlans PurchaseOrders -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Procurement PurchaseRequests PurchaseRequestDetails MonthlyPurchasePlans MonthlyPurchasePlanItems PurchaseOrders PurchaseOrderDetails PurchaseOrderPlanLinks InboundRequestPlanLinks -->

Database `MMS_Procurement`.

### `PurchaseRequests`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PRNumber` | `NVARCHAR(32)` | Không | — | — |
| `RequesterUserId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `RequiredDate` | `DATE` | Có | — | — |
| `Purpose` | `NVARCHAR(500)` | Không | — | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Draft'` | — |
| `EstimatedAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `ApprovedByUserId` | `INT` | Có | — | — |
| `ApprovedAt` | `DATETIME2(3)` | Có | — | — |
| `RejectionReason` | `NVARCHAR(500)` | Có | — | — |
| `ConvertedPurchaseOrderId` | `INT` | Có | — | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_PurchaseRequests_Number] UNIQUE NONCLUSTERED ([PRNumber])`
- `CONSTRAINT [CK_PurchaseRequests_Status] CHECK ([Status]=N'Cancelled' OR [Status]=N'ConvertedToPO' OR [Status]=N'Rejected' OR [Status]=N'Approved' OR [Status]=N'Submitted' OR [Status]=N'Draft')`
- `CONSTRAINT [FK_PurchaseRequests_PO] FOREIGN KEY ([ConvertedPurchaseOrderId]) REFERENCES dbo.[PurchaseOrders] ([Id])`

### `PurchaseRequestDetails`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PurchaseRequestId` | `INT` | Không | — | — |
| `LineNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `SuggestedSupplierId` | `INT` | Có | — | — |
| `RequestedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `EstimatedUnitPrice` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `LineAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_PurchaseRequestDetails_Qty] CHECK ([RequestedQuantity]>(0))`
- `CONSTRAINT [FK_PurchaseRequestDetails_PR] FOREIGN KEY ([PurchaseRequestId]) REFERENCES dbo.[PurchaseRequests] ([Id]) ON DELETE CASCADE`
- `CREATE INDEX [IX_PurchaseRequestDetails_PR] ON dbo.[PurchaseRequestDetails] ([PurchaseRequestId])`

### `MonthlyPurchasePlans`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PlanCode` | `NVARCHAR(32)` | Không | — | — |
| `PlanYear` | `INT` | Không | — | — |
| `PlanMonth` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Draft'` | — |
| `TotalPlannedAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `CreatedByUserId` | `INT` | Không | — | — |
| `ApprovedByUserId` | `INT` | Có | — | — |
| `ApprovedAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_MonthlyPurchasePlans_MonthWh] UNIQUE NONCLUSTERED ([PlanYear], [PlanMonth], [WarehouseId])`
- `CONSTRAINT [UQ_MonthlyPurchasePlans_Code] UNIQUE NONCLUSTERED ([PlanCode])`
- `CONSTRAINT [CK_MonthlyPurchasePlans_Month] CHECK ([PlanMonth]>=(1) AND [PlanMonth]<=(12))`
- `CONSTRAINT [CK_MonthlyPurchasePlans_Status] CHECK ([Status]=N'Closed' OR [Status]=N'Approved' OR [Status]=N'Submitted' OR [Status]=N'Draft')`

### `MonthlyPurchasePlanItems`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PlanId` | `INT` | Không | — | — |
| `SupplierId` | `INT` | Có | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `CurrentStockSnapshot` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `MinStockLevel` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `AvgMonthlyUsage` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `SuggestedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `PlannedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `UnitPrice` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `PlannedAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `OrderedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_MonthlyPlanItems_Mat] UNIQUE NONCLUSTERED ([PlanId], [MaterialId])`
- `CONSTRAINT [CK_MonthlyPlanItems_Planned] CHECK ([PlannedQuantity]>=(0))`
- `CONSTRAINT [FK_MonthlyPlanItems_Plan] FOREIGN KEY ([PlanId]) REFERENCES dbo.[MonthlyPurchasePlans] ([Id]) ON DELETE CASCADE`
- `CREATE INDEX [IX_MonthlyPlanItems_Plan] ON dbo.[MonthlyPurchasePlanItems] ([PlanId])`

### `PurchaseOrders`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PONumber` | `NVARCHAR(32)` | Không | — | — |
| `SupplierName` | `NVARCHAR(200)` | Không | — | — |
| `SupplierCode` | `NVARCHAR(32)` | Có | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `OrderDate` | `DATE` | Không | — | — |
| `ExpectedDate` | `DATE` | Có | — | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Draft'` | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `CancelReason` | `NVARCHAR(500)` | Có | — | — |
| `CreatedByUserId` | `INT` | Không | — | — |
| `SubmittedAt` | `DATETIME2(3)` | Có | — | — |
| `SentAt` | `DATETIME2(3)` | Có | — | — |
| `CompletedAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `SupplierId` | `INT` | Có | — | — |
| `SupplierEmail` | `NVARCHAR(200)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_PurchaseOrders_Number] UNIQUE NONCLUSTERED ([PONumber])`
- `CONSTRAINT [CK_PurchaseOrders_Status] CHECK ([Status]=N'Cancelled' OR [Status]=N'CancelRequested' OR [Status]=N'Completed' OR [Status]=N'PartiallyReceived' OR [Status]=N'Sent' OR [Status]=N'Submitted' OR [Status]=N'Draft')`
- `CONSTRAINT [CK_PurchaseOrders_Total] CHECK ([TotalAmount]>=(0))`
- `CONSTRAINT [CK_PurchaseOrders_Dates] CHECK ([ExpectedDate] IS NULL OR [ExpectedDate]>=[OrderDate])`
- `CREATE INDEX [IX_PurchaseOrders_Status] ON dbo.[PurchaseOrders] ([Status], [OrderDate] DESC)`
- `CREATE INDEX [IX_PurchaseOrders_Warehouse] ON dbo.[PurchaseOrders] ([WarehouseId], [Status])`

### `PurchaseOrderDetails`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PurchaseOrderId` | `INT` | Không | — | — |
| `LineNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `OrderedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `ReceivedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `UnitPrice` | `DECIMAL(18,2)` | Không | — | — |
| `LineAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `PackingRequired` | `BIT` | Không | `(0)` | — |
| `MasterMaterialSize` | `DECIMAL(18,4)` | Không | `(1)` | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `ShortageReasonId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_PurchaseOrderDetails_Material] UNIQUE NONCLUSTERED ([PurchaseOrderId], [MaterialId])`
- `CONSTRAINT [UQ_PurchaseOrderDetails_Line] UNIQUE NONCLUSTERED ([PurchaseOrderId], [LineNumber])`
- `CONSTRAINT [CK_PurchaseOrderDetails_Ordered] CHECK ([OrderedQuantity]>(0))`
- `CONSTRAINT [CK_PurchaseOrderDetails_Received] CHECK ([ReceivedQuantity]>=(0))`
- `CONSTRAINT [CK_PurchaseOrderDetails_NotOver] CHECK ([ReceivedQuantity]<=[OrderedQuantity])`
- `CONSTRAINT [CK_PurchaseOrderDetails_UnitPrice] CHECK ([UnitPrice]>=(0))`
- `CONSTRAINT [CK_PurchaseOrderDetails_Size] CHECK ([MasterMaterialSize]>(0))`
- `CONSTRAINT [FK_PurchaseOrderDetails_PO] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[PurchaseOrders] ([Id]) ON DELETE CASCADE`
- `CREATE INDEX [IX_PurchaseOrderDetails_PO] ON dbo.[PurchaseOrderDetails] ([PurchaseOrderId])`
- `CREATE INDEX [IX_PurchaseOrderDetails_Material] ON dbo.[PurchaseOrderDetails] ([MaterialId])`

### `PurchaseOrderPlanLinks`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PlanItemId` | `INT` | Không | — | — |
| `PurchaseOrderDetailId` | `INT` | Không | — | — |
| `Quantity` | `DECIMAL(18,4)` | Không | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [FK_PoPlanLinks_PlanItem] FOREIGN KEY ([PlanItemId]) REFERENCES dbo.[MonthlyPurchasePlanItems] ([Id]) ON DELETE CASCADE`
- `CONSTRAINT [FK_PoPlanLinks_PoDetail] FOREIGN KEY ([PurchaseOrderDetailId]) REFERENCES dbo.[PurchaseOrderDetails] ([Id]) ON DELETE CASCADE`

### `InboundRequestPlanLinks`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PlanItemId` | `INT` | Không | — | — |
| `InboundRequestDetailId` | `INT` | Không | — | — |
| `Quantity` | `DECIMAL(18,4)` | Không | — | — |
| `HeldQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [FK_InbPlanLinks_PlanItem] FOREIGN KEY ([PlanItemId]) REFERENCES dbo.[MonthlyPurchasePlanItems] ([Id]) ON DELETE CASCADE`
- `CONSTRAINT [FK_InbPlanLinks_Detail] FOREIGN KEY ([InboundRequestDetailId]) REFERENCES dbo.[InboundRequestDetails] ([Id]) ON DELETE CASCADE`
- `CREATE INDEX [IX_InbPlanLinks_PlanItem] ON dbo.[InboundRequestPlanLinks] ([PlanItemId])`
- `CREATE INDEX [IX_InbPlanLinks_Detail] ON dbo.[InboundRequestPlanLinks] ([InboundRequestDetailId])`

<!-- AUTO:END tables Procurement PurchaseRequests PurchaseRequestDetails MonthlyPurchasePlans MonthlyPurchasePlanItems PurchaseOrders PurchaseOrderDetails PurchaseOrderPlanLinks InboundRequestPlanLinks -->

## 6. Phụ thuộc và điểm cần biết

- **Nghe:** `warehouse.purchase-order.received`, `warehouse.inbound-request.received`, `warehouse.receiving-cancel.decided`. Event mang số lũy kế nên đến lặp hay đến muộn vẫn ra cùng kết quả.
- **Phát:** `procurement.purchase-order.sent`, `procurement.receiving.cancel-requested`, `procurement.supplier-email.requested`.
- Hai API gợi ý (`low-stock-suggestions`, `po-month/suggestions`) và API kiện (`/packages`) nằm ở Warehouse vì cần số tồn; gateway tách đường.
- Màn PR và PO dùng được nhưng không có trên menu, giống bản cũ. *Cần nghiệp vụ xác nhận.*
