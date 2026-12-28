# 05 — Lấy hàng và xuất kho

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Warehouse/MMS.Warehouse.Api`, cổng dev 5104; thư mục `Features/Picking/` |
| Màn hình | `frontend/mms-web/src/app/features/outbound/`: Picking (PC), Picking (Tablet), Barcode Picking |
| Kênh trực tiếp | SignalR `/hubs/picking` |
| Test | `IssueFlowTests`, `BusinessRuleTests` PICK-01 tới PICK-07 |

## 1. Phạm vi

Thủ kho nhận phiếu, quét hoặc nhập số thực lấy, rồi chốt. Chỉ bước chốt mới trừ tồn.

## 2. Trạng thái

| Đối tượng | Trạng thái |
|---|---|
| Lệnh lấy hàng (`FulfillmentStatus`) | `NotStarted` → `Picking` → `PartiallyIssued` hoặc `Completed` |
| Phiên lấy hàng kết thúc do | `Completed`, `Released`, `ForceReleased`, `AutoReleased` |
| Kiểu quét | `Package` (nguyên kiện), `Loose` (số lẻ) |

## 3. Quy tắc nghiệp vụ

**Nhận phiếu**

- Mỗi phiếu một người. Hai người nhận cùng lúc thì chỉ mục duy nhất ở database cho đúng một người.
- Phiên hết hạn sau 30 phút không thao tác; mỗi lần quét gia hạn lại. Job nền `PickingClaimReaper` thu hồi phiên quá hạn.
- Người có quyền `Picking.ForceRelease` thu hồi được phiên của người khác, phải ghi lý do.

**Quét**

- Theo thứ tự lô: lô nhập trước (FIFO) hoặc hết hạn trước (FEFO) phải hết rồi mới tới lô sau. Hệ thống trừ phần chính phiếu này đã quét trước khi xét.
- Chặn kiện sai kho, sai vật tư, không còn sẵn sàng, đã quét, hoặc làm vượt số yêu cầu.
- Mỗi lần quét mang `ScanId`; gửi lại cùng mã không tính hai lần.
- Vật tư đóng kiện mà lấy lẻ thì phải chỉ rõ kiện nào được bóc.
- Bỏ một lần quét phải có lý do; lần quét bị bỏ vẫn lưu lại.
- Lần quét bị từ chối cũng được ghi vào `PickingExceptionLogs`.

**Nhập số thực lấy**

Trên PC và tablet, thủ kho gõ tổng số; hệ thống tự chọn kiện theo đúng thứ tự lô.

**Chốt**

Một transaction làm tất cả: trừ lô, trừ số dư, chuyển kiện sang `Issued`, ghi sổ kho, đóng phiên, ghi event `GoodsIssued`. Transaction khóa kiện trước rồi mới khóa lô, để hai phiếu chốt cùng lúc không khóa chéo nhau.

- Lấy thiếu thì mỗi dòng thiếu phải có lý do mới chốt được.
- Một phiếu chỉ xuất một lần.
- Kỳ kế toán của ngày xuất đã đóng thì không chốt được.
- Tồn xuống dưới mức tối thiểu thì phát `LowStockDetected`.

## 4. API

<!-- AUTO:BEGIN api Warehouse Picking QrCodes -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/picking/resolve/{requestNumber}` | Quét Request QR: xem yêu cầu nào, ai đang giữ. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/picking/queue` | Hàng chờ lấy hàng của màn Picking (PC): phiếu đã GPS duyệt, chưa xuất xong, kèm tiến độ và người đang giữ phiếu. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/picking/desktop-lines` | Danh sách phẳng các dòng vật tư (mode: Pending hoặc Issued) cho màn Picking (PC). | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/picking/{requestId}` | Bảng picking của một yêu cầu. | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/picking/{requestId}/exceptions` | Nhật ký các lần quét lỗi (sai kho, sai vật tư, vi phạm FIFO, kiện không Available). | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/picking/claim` | Nhận yêu cầu về mình để lấy hàng. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/picking/{requestId}/release` | Người đang giữ tự thả phiên. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/picking/{requestId}/force-release` | GPS hoặc Admin cưỡng chế thu hồi, bắt buộc có lý do. | `Picking.ForceRelease` | `Picking.ForceRelease` | Admin, GPS, WarehouseManager |
| `POST /api/picking/{requestId}/scan-package` | Quét một kiện. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/picking/{requestId}/scan-part` | Quét mã vật tư: cộng một size (vật tư chia kiện) hoặc một đơn vị. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/picking/{requestId}/loose-quantity` | Nhập số lượng lẻ. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/picking/{requestId}/lines/{detailId}/shortage-reason` | Chọn / bỏ chọn lý do thiếu hàng cho một dòng (master Shortage Reasons). | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/picking/{requestId}/lines/{detailId}/actual-quantity` | Màn tablet: gõ thẳng số thực đã lấy cho một dòng. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/picking/{requestId}/scans/{scanId}/void` | Hủy một lần quét ghi nhầm. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/picking/{requestId}/complete` | Hoàn tất xuất kho, hoặc đóng thiếu hàng kèm lý do. | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/qr/{payload}` | Ảnh PNG của mã QR cho một chuỗi mã. | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/picking/resolve/{requestNumber}

Quét Request QR: xem yêu cầu nào, ai đang giữ.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | No issue request found with number {requestNumber}. |

#### GET /api/picking/{requestId}

Bảng picking của một yêu cầu.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department and you do not have permission to view it. |
| 403 | `FORBIDDEN` | This request falls under another approver's scope.<br>Warehouse staff can only view GPS-approved issue requests.<br>You do not have permission to view this issue request. |
| 403 | `NOT_REQUEST_OWNER` | You can only view issue requests that you created. |
| 404 | `NOT_FOUND` | Issue request not found. |

#### GET /api/picking/{requestId}/exceptions

Nhật ký các lần quét lỗi (sai kho, sai vật tư, vi phạm FIFO, kiện không Available).

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department and you do not have permission to view it. |
| 403 | `FORBIDDEN` | This request falls under another approver's scope.<br>Warehouse staff can only view GPS-approved issue requests.<br>You do not have permission to view this issue request. |
| 403 | `NOT_REQUEST_OWNER` | You can only view issue requests that you created. |
| 404 | `NOT_FOUND` | Issue request not found. |

#### POST /api/picking/claim

Nhận yêu cầu về mình để lấy hàng.

`ClaimRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `requestNumber` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | No issue request found with number {requestNumber}. |
| 409 | `PICKING_ALREADY_CLAIMED` | This request is currently being picked by {ClaimedByUserName}.<br>— |
| 422 | `ALREADY_ISSUED` | Issue request {RequestNumber} has already been fully issued. |
| 422 | `REQUEST_NOT_PICKABLE` | Issue request {RequestNumber} has not been approved by GPS and cannot be picked yet. |

Ghi audit: `PickingAutoRelease`, `PickingClaim`.

#### POST /api/picking/{requestId}/release

Người đang giữ tự thả phiên.

`ReleaseClaimRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `reason` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `FORBIDDEN` | You do not have permission to force-release a picking session. |
| 403 | `NOT_CLAIM_OWNER` | Only the current session holder can release this picking session. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `CONCURRENCY_CONFLICT` | This picking session was just released by another user. |
| 422 | `NO_ACTIVE_CLAIM` | No one is currently picking this request. |
| 422 | `REASON_REQUIRED` | Force-release reason is required. |

Ghi audit: `PickingForceRelease`, `PickingRelease`.

#### POST /api/picking/{requestId}/force-release

GPS hoặc Admin cưỡng chế thu hồi, bắt buộc có lý do.

`ReleaseClaimRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `reason` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `FORBIDDEN` | You do not have permission to force-release a picking session. |
| 403 | `NOT_CLAIM_OWNER` | Only the current session holder can release this picking session. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `CONCURRENCY_CONFLICT` | This picking session was just released by another user. |
| 422 | `NO_ACTIVE_CLAIM` | No one is currently picking this request. |
| 422 | `REASON_REQUIRED` | Force-release reason is required. |

Ghi audit: `PickingForceRelease`, `PickingRelease`.

#### POST /api/picking/{requestId}/scan-package

Quét một kiện.

`ScanPackageRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `scanId` | `Guid` | Có | — |
| `packageNumber` | `string` | Có | — |
| `clientScannedAt` | `DateTime?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_CLAIM_OWNER` | This request is currently being picked by {ClaimedByUserName}. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 404 | `PACKAGE_NOT_FOUND` | No package found with number {PackageNumber}. |
| 409 | `CLAIM_EXPIRED` | Picking session expired due to inactivity. Scan the Request QR again to continue. |
| 409 | `PACKAGE_ALREADY_SCANNED` | Package {PackageNumber} has already been scanned for this or another request. |
| 422 | `EXCEEDS_REQUESTED` | Scanning this package exceeds requested quantity: scanned {current}, package {Quantity}, requested {RequestedQuantity}. |
| 422 | `FIFO_VIOLATION` | {MaterialCode} requires FIFO picking. The oldest lot to pick first is {LotNumber} (received {ReceiptDate}), not {LotNumber}. |
| 422 | `MATERIAL_NOT_IN_REQUEST` | Material {MaterialCode} is not in issue request {RequestNumber}. |
| 422 | `NO_ACTIVE_CLAIM` | This request has not been claimed yet. Scan the Request QR to start picking. |
| 422 | `PACKAGE_NOT_AVAILABLE` | Package {PackageNumber} is currently in \"{Status}\" status and cannot be issued. |
| 422 | `PACKAGE_WRONG_WAREHOUSE` | Package {PackageNumber} belongs to another warehouse and cannot be picked for this request. |

Ghi audit: `PickingScan`.

#### POST /api/picking/{requestId}/scan-part

Quét mã vật tư: cộng một size (vật tư chia kiện) hoặc một đơn vị.

`ScanPartRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `scanId` | `Guid` | Có | — |
| `materialCode` | `string` | Có | — |
| `clientScannedAt` | `DateTime?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_CLAIM_OWNER` | This request is currently being picked by {ClaimedByUserName}. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `CLAIM_EXPIRED` | Picking session expired due to inactivity. Scan the Request QR again to continue. |
| 422 | `EXCEEDS_REQUESTED` | {MaterialCode} has already been picked in full ({RequestedQuantity}). |
| 422 | `INSUFFICIENT_STOCK` | Available stock of {MaterialCode} is only {available}.<br>{MaterialCode}: only {remaining} of {delta} could be taken from the packages on hand. |
| 422 | `MATERIAL_NOT_IN_REQUEST` | Material {code} is not in issue request {RequestNumber}. |
| 422 | `NO_ACTIVE_CLAIM` | This request has not been claimed yet. Scan the Request QR to start picking. |

Ghi audit: `PickingScan`.

#### POST /api/picking/{requestId}/loose-quantity

Nhập số lượng lẻ.

`LooseQuantityRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `scanId` | `Guid` | Có | — |
| `issueRequestDetailId` | `int` | Có | — |
| `quantity` | `decimal` | Có | — |
| `packageNumber` | `string?` | Không | — |
| `clientScannedAt` | `DateTime?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_CLAIM_OWNER` | This request is currently being picked by {ClaimedByUserName}. |
| 404 | `NOT_FOUND` | Issue request not found.<br>Package {number} not found. |
| 409 | `CLAIM_EXPIRED` | Picking session expired due to inactivity. Scan the Request QR again to continue. |
| 409 | `PACKAGE_ALREADY_SCANNED` | Package {PackageNumber} has already been scanned as a full package and cannot be opened for loose picking. |
| 422 | `EXCEEDS_REQUESTED` | Entering {Quantity} exceeds requested quantity: scanned {current} of {RequestedQuantity}. |
| 422 | `FIFO_VIOLATION` | {MaterialCode} requires FIFO picking. The oldest lot to pick first is {LotNumber} (received {ReceiptDate}), not {LotNumber}. |
| 422 | `INSUFFICIENT_STOCK` | Available stock of {MaterialCode} is only {available}.<br>Package {PackageNumber} only has {left} remaining. |
| 422 | `LOOSE_EXCEEDS_PACK_SIZE` | {MaterialCode} has pack size {MasterMaterialSize}, so loose quantity must be less than {MasterMaterialSize}. Already entered loose: {looseSoFar}; please scan full packages for the remainder. |
| 422 | `MATERIAL_NOT_IN_REQUEST` | This material line does not belong to the issue request being picked. |
| 422 | `NO_ACTIVE_CLAIM` | This request has not been claimed yet. Scan the Request QR to start picking. |
| 422 | `OPENED_PACKAGE_REQUIRED` | {MaterialCode} has pack size {MasterMaterialSize}: please scan the opened package to pick loose quantity. |
| 422 | `PACKAGE_NOT_AVAILABLE` | Package {PackageNumber} is currently in '{Status}' status. |
| 422 | `PACKAGE_WRONG_MATERIAL` | Package {PackageNumber} contains {MaterialCode}, not {MaterialCode}. |
| 422 | `PACKAGE_WRONG_WAREHOUSE` | Package {PackageNumber} belongs to another warehouse. |
| 422 | `VALIDATION_FAILED` | Quantity must be greater than 0. |

Ghi audit: `PickingScan`.

#### POST /api/picking/{requestId}/lines/{detailId}/shortage-reason

Chọn / bỏ chọn lý do thiếu hàng cho một dòng (master Shortage Reasons).

`SetLineShortageReasonRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `shortageReasonId` | `int?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_CLAIM_OWNER` | This request is currently being picked by {ClaimedByUserName}. |
| 404 | `NOT_FOUND` | Issue request not found.<br>Không tìm thấy bản ghi |
| 409 | `CLAIM_EXPIRED` | Picking session expired due to inactivity. Scan the Request QR again to continue. |
| 422 | `MATERIAL_NOT_IN_REQUEST` | This material line does not belong to the issue request being picked. |
| 422 | `NO_ACTIVE_CLAIM` | This request has not been claimed yet. Scan the Request QR to start picking. |
| 422 | `VALIDATION_FAILED` | {MaterialCode} has been picked in full; no shortage reason is needed.<br>Shortage reason {Code} is no longer in use.<br>Shortage reason {Code} does not apply to picking. |

Ghi audit: `Update`.

#### POST /api/picking/{requestId}/lines/{detailId}/actual-quantity

Màn tablet: gõ thẳng số thực đã lấy cho một dòng.

`SetLineActualQuantityRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `quantity` | `decimal` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_CLAIM_OWNER` | This request is currently being picked by {ClaimedByUserName}. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `CLAIM_EXPIRED` | Picking session expired due to inactivity. Scan the Request QR again to continue. |
| 422 | `EXCEEDS_REQUESTED` | {MaterialCode}: actual {target} exceeds the requested {RequestedQuantity}. |
| 422 | `INSUFFICIENT_STOCK` | Available stock of {MaterialCode} is only {available}.<br>{MaterialCode}: only {remaining} of {delta} could be taken from the packages on hand. |
| 422 | `MATERIAL_NOT_IN_REQUEST` | This material line does not belong to the issue request being picked. |
| 422 | `NO_ACTIVE_CLAIM` | This request has not been claimed yet. Scan the Request QR to start picking. |
| 422 | `VALIDATION_FAILED` | Actual quantity cannot be negative. |

Ghi audit: `PickingScan`.

#### POST /api/picking/{requestId}/scans/{scanId}/void

Hủy một lần quét ghi nhầm.

`VoidScanRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_CLAIM_OWNER` | This request is currently being picked by {ClaimedByUserName}. |
| 404 | `NOT_FOUND` | Issue request not found.<br>Scan record not found. |
| 409 | `CLAIM_EXPIRED` | Picking session expired due to inactivity. Scan the Request QR again to continue. |
| 409 | `SCAN_ALREADY_VOIDED` | This scan has already been voided. |
| 422 | `NO_ACTIVE_CLAIM` | This request has not been claimed yet. Scan the Request QR to start picking. |
| 422 | `REASON_REQUIRED` | Reason is required to void a scan. |
| 422 | `VALIDATION_FAILED` | This scan does not belong to the issue request being picked. |

Ghi audit: `PickingScanVoid`.

#### POST /api/picking/{requestId}/complete

Hoàn tất xuất kho, hoặc đóng thiếu hàng kèm lý do.

`CompleteIssueRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `closeShort` | `bool` | Có | — |
| `reason` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_CLAIM_OWNER` | This request is currently being picked by {ClaimedByUserName}. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `ALREADY_ISSUED` | Issue request {RequestNumber} has already been issued. |
| 409 | `CONCURRENCY_CONFLICT` | Request status was just modified by another user. |
| 409 | `PACKAGE_NOT_AVAILABLE` | Package {PackageNumber} changed after scanning; unable to deduct loose quantity.<br>Package {PackageNumber} is no longer available with the quantity that was scanned ({Quantity}). |
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is closed; no additional inventory transactions can be posted to this period. |
| 422 | `INSUFFICIENT_STOCK` | Lot {LotNumber} does not have enough stock ({Quantity} required) to issue.<br>Available stock of {MaterialCode} is insufficient for loose picking. {Message} |
| 422 | `NOTHING_PICKED` | Nothing has been scanned yet; cannot complete issue. |
| 422 | `NO_ACTIVE_CLAIM` | No active picking session exists for this request. |
| 422 | `PICKING_INCOMPLETE` | Some lines have not been fully picked. Continue picking or short-close with a reason. |
| 422 | `REASON_REQUIRED` | Every short line needs a shortage reason before the issue can be closed. |

Phát event: `warehouse.goods.issued`, `warehouse.stock.low`.

Ghi audit: `CloseShort`, `CompleteIssue`.

<!-- AUTO:END api Warehouse Picking QrCodes -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Warehouse PickOrders PickOrderLines CancelledRequests PickingSessions PickingScans PickingExceptionLogs IssueTransactions IssueTransactionLines -->

Database `MMS_Warehouse`.

### `PickOrders`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | khóa chính |
| `RequestNumber` | `NVARCHAR(32)` | Không | — | — |
| `RequesterUserId` | `INT` | Không | — | — |
| `DepartmentId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `AssignedLeaderUserId` | `INT` | Có | — | — |
| `BackupLeaderUserId` | `INT` | Có | — | — |
| `AssignedGpsUserId` | `INT` | Có | — | — |
| `RequestDate` | `DATETIME2(3)` | Không | — | — |
| `RequiredDate` | `DATE` | Có | — | — |
| `Purpose` | `NVARCHAR(500)` | Không | — | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `ApprovalStatus` | `NVARCHAR(24)` | Không | — | — |
| `FulfillmentStatus` | `NVARCHAR(24)` | Không | `N'NotStarted') CONSTRAINT CK_PickOrders_Fulfillment CHECK (FulfillmentStatus IN (N'NotStarted', N'Picking', N'PartiallyIssued', N'Completed')` | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | — | — |
| `BudgetAmount` | `DECIMAL(18,2)` | Không | — | — |
| `IssuedAmount` | `DECIMAL(18,2)` | Không | `0` | — |
| `ApprovedAt` | `DATETIME2(3)` | Không | — | — |
| `CompletedAt` | `DATETIME2(3)` | Có | — | — |
| `ClosingReason` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `SYSUTCDATETIME()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |

### `PickOrderLines`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | khóa chính |
| `IssueRequestId` | `INT` | Không | — | — |
| `LineNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `RequestedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `IssuedQuantity` | `DECIMAL(18,4)` | Không | `0` | — |
| `UnitPrice` | `DECIMAL(18,2)` | Không | — | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | — | — |
| `RequiredDate` | `DATE` | Có | — | — |
| `BudgetRequired` | `BIT` | Không | — | — |
| `PackingRequired` | `BIT` | Không | — | — |
| `FifoRequired` | `BIT` | Không | — | — |
| `MasterMaterialSize` | `DECIMAL(18,4)` | Không | — | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `ShortageReasonId` | `INT` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `SYSUTCDATETIME()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT CK_PickOrderLines_Issued CHECK (IssuedQuantity >= 0 AND IssuedQuantity <= RequestedQuantity)`
- `CREATE INDEX IX_PickOrderLines_Order ON dbo.PickOrderLines (IssueRequestId)`

### `CancelledRequests`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `RequestId` | `INT` | Không | — | khóa chính |

### `PickingSessions`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `IssueRequestId` | `INT` | Không | — | — |
| `ClaimedByUserId` | `INT` | Không | — | — |
| `ClaimedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `ExpiresAt` | `DATETIME2(3)` | Không | — | — |
| `LastScanAt` | `DATETIME2(3)` | Có | — | — |
| `ReleasedAt` | `DATETIME2(3)` | Có | — | — |
| `ReleasedByUserId` | `INT` | Có | — | — |
| `ReleaseType` | `NVARCHAR(16)` | Có | — | — |
| `ReleaseReason` | `NVARCHAR(500)` | Có | — | — |
| `DeviceId` | `NVARCHAR(64)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_PickingSessions_Expires] CHECK ([ExpiresAt]>[ClaimedAt])`
- `CONSTRAINT [CK_PickingSessions_ReleaseType] CHECK ([ReleaseType] IS NULL OR ([ReleaseType]=N'AutoReleased' OR [ReleaseType]=N'ForceReleased' OR [ReleaseType]=N'Released' OR [ReleaseType]=N'Completed'))`
- `CONSTRAINT [CK_PickingSessions_ReleasePair] CHECK ([ReleasedAt] IS NULL AND [ReleaseType] IS NULL OR [ReleasedAt] IS NOT NULL AND [ReleaseType] IS NOT NULL)`
- `CONSTRAINT [FK_PickingSessions_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[PickOrders] ([Id])`
- `CREATE UNIQUE INDEX [UX_PickingSessions_ActiveClaim] ON dbo.[PickingSessions] ([IssueRequestId]) WHERE ([ReleasedAt] IS NULL)`
- `CREATE INDEX [IX_PickingSessions_Expiry] ON dbo.[PickingSessions] ([ExpiresAt]) INCLUDE ([IssueRequestId], [ClaimedByUserId]) WHERE ([ReleasedAt] IS NULL)`

### `PickingScans`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PickingSessionId` | `INT` | Không | — | — |
| `IssueRequestId` | `INT` | Không | — | — |
| `IssueRequestDetailId` | `INT` | Không | — | — |
| `ScanId` | `UNIQUEIDENTIFIER` | Không | — | — |
| `ScanType` | `NVARCHAR(16)` | Không | — | — |
| `PackageId` | `INT` | Có | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `LotId` | `INT` | Có | — | — |
| `Quantity` | `DECIMAL(18,4)` | Không | — | — |
| `ScannedByUserId` | `INT` | Không | — | — |
| `DeviceId` | `NVARCHAR(64)` | Có | — | — |
| `ClientScannedAt` | `DATETIME2(3)` | Có | — | — |
| `VoidedAt` | `DATETIME2(3)` | Có | — | — |
| `VoidedByUserId` | `INT` | Có | — | — |
| `VoidReason` | `NVARCHAR(500)` | Có | — | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_PickingScans_ScanId] UNIQUE NONCLUSTERED ([ScanId])`
- `CONSTRAINT [CK_PickingScans_Quantity] CHECK ([Quantity]>(0))`
- `CONSTRAINT [CK_PickingScans_Type] CHECK ([ScanType]=N'Loose' OR [ScanType]=N'Package')`
- `CONSTRAINT [CK_PickingScans_VoidPair] CHECK ([VoidedAt] IS NULL AND [VoidedByUserId] IS NULL OR [VoidedAt] IS NOT NULL AND [VoidedByUserId] IS NOT NULL)`
- `CONSTRAINT [CK_PickingScans_PackagePair] CHECK ([ScanType]=N'Loose' OR [PackageId] IS NOT NULL)`
- `CONSTRAINT [FK_PickingScans_Session] FOREIGN KEY ([PickingSessionId]) REFERENCES dbo.[PickingSessions] ([Id])`
- `CONSTRAINT [FK_PickingScans_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[PickOrders] ([Id])`
- `CONSTRAINT [FK_PickingScans_Detail] FOREIGN KEY ([IssueRequestDetailId]) REFERENCES dbo.[PickOrderLines] ([Id])`
- `CONSTRAINT [FK_PickingScans_Package] FOREIGN KEY ([PackageId]) REFERENCES dbo.[Packages] ([Id])`
- `CONSTRAINT [FK_PickingScans_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])`
- `CREATE UNIQUE INDEX [UX_PickingScans_Package] ON dbo.[PickingScans] ([PackageId]) WHERE ([PackageId] IS NOT NULL AND [VoidedAt] IS NULL AND [ScanType]=N'Package')`
- `CREATE INDEX [IX_PickingScans_Session] ON dbo.[PickingScans] ([PickingSessionId], [CreatedAt]) INCLUDE ([IssueRequestDetailId], [ScanType], [Quantity], [VoidedAt])`
- `CREATE INDEX [IX_PickingScans_Package_Active] ON dbo.[PickingScans] ([PackageId]) INCLUDE ([ScanType], [Quantity], [IssueRequestId]) WHERE ([PackageId] IS NOT NULL AND [VoidedAt] IS NULL)`

### `PickingExceptionLogs`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `IssueRequestId` | `INT` | Có | — | — |
| `RequestNumber` | `NVARCHAR(32)` | Có | — | — |
| `PackageNumber` | `NVARCHAR(64)` | Có | — | — |
| `ExceptionType` | `NVARCHAR(48)` | Không | — | — |
| `ErrorCode` | `NVARCHAR(48)` | Không | — | — |
| `Message` | `NVARCHAR(500)` | Không | — | — |
| `UserId` | `INT` | Có | — | — |
| `DeviceId` | `NVARCHAR(64)` | Có | — | — |
| `IPAddress` | `NVARCHAR(64)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [FK_PickEx_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[PickOrders] ([Id])`
- `CREATE INDEX [IX_PickingExceptionLogs_Request] ON dbo.[PickingExceptionLogs] ([IssueRequestId], [CreatedAt] DESC)`

### `IssueTransactions`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `TransactionNumber` | `NVARCHAR(32)` | Không | — | — |
| `IssueRequestId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `IssuedByUserId` | `INT` | Không | — | — |
| `TransactionDate` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `TotalQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | — | — |
| `IsShortClosed` | `BIT` | Không | `(0)` | — |
| `ClosingReason` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_IssueTransactions_Request] UNIQUE NONCLUSTERED ([IssueRequestId])`
- `CONSTRAINT [UQ_IssueTransactions_Number] UNIQUE NONCLUSTERED ([TransactionNumber])`
- `CONSTRAINT [CK_IssueTransactions_Total] CHECK ([TotalQuantity]>=(0) AND [TotalAmount]>=(0))`
- `CONSTRAINT [CK_IssueTransactions_ShortReason] CHECK ([IsShortClosed]=(0) OR [ClosingReason] IS NOT NULL AND len(ltrim(rtrim([ClosingReason])))>(0))`
- `CONSTRAINT [FK_IssueTransactions_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[PickOrders] ([Id])`

### `IssueTransactionLines`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `IssueTransactionId` | `INT` | Không | — | — |
| `IssueRequestDetailId` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `LotId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `Quantity` | `DECIMAL(18,4)` | Không | — | — |
| `UnitCost` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `UnitPrice` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `Amount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_IssueTransactionLines_Quantity] CHECK ([Quantity]>(0))`
- `CONSTRAINT [FK_IssueTransactionLines_Transaction] FOREIGN KEY ([IssueTransactionId]) REFERENCES dbo.[IssueTransactions] ([Id]) ON DELETE CASCADE`
- `CONSTRAINT [FK_IssueTransactionLines_Detail] FOREIGN KEY ([IssueRequestDetailId]) REFERENCES dbo.[PickOrderLines] ([Id])`
- `CONSTRAINT [FK_IssueTransactionLines_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])`
- `CREATE INDEX [IX_IssueTransactionLines_Transaction] ON dbo.[IssueTransactionLines] ([IssueTransactionId]) INCLUDE ([IssueRequestDetailId], [LotId], [Quantity], [Amount])`

<!-- AUTO:END tables Warehouse PickOrders PickOrderLines CancelledRequests PickingSessions PickingScans PickingExceptionLogs IssueTransactions IssueTransactionLines -->

## 6. Phụ thuộc và điểm cần biết

- **Nghe:** `requisition.issue-request.approved`, `requisition.issue-request.cancel-requested`.
- **Phát:** `warehouse.picking.progress-changed`, `warehouse.goods.issued`, `warehouse.issue-cancel.decided`, `warehouse.stock.low`.
- SignalR chỉ báo "phiếu này vừa đổi"; dữ liệu vẫn lấy qua API. Chạy nhiều bản thì Redis chuyển tín hiệu giữa các bản. Client vào thẳng WebSocket nên không cần sticky session.
- Mất kênh trực tiếp thì màn hình đổi nhãn `Live` thành `Polling` và tự hỏi lại.
